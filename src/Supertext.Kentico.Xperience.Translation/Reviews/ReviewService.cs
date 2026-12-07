using System.Text.Json;
using CMS.Core;
using CMS.DataEngine;
using CMS.ContentEngine.Internal;
using CMS.Websites.Internal;
using Microsoft.Extensions.Caching.Memory;
using Supertext.Kentico.Xperience.Translation.Core;
using Supertext.Kentico.Xperience.Translation.Sdk.Files;
using Supertext.Kentico.Xperience.Translation.Services;
using V2 = Supertext.Kentico.Xperience.Translation.Sdk.V2;

namespace Supertext.Kentico.Xperience.Translation.Reviews;

/// <summary>An item of a review order.</summary>
/// <param name="ContentItemId">The content item.</param>
/// <param name="WebPage">For a web page: the page and its channel (found automatically when null and the item is a page).</param>
public sealed record ReviewItem(int ContentItemId, WebPageRef WebPage = null);

/// <summary>What to quote: one or more items from one source language into several languages.</summary>
/// <param name="Items">The items (at most <see cref="ReviewLogic.MaxItems"/>).</param>
/// <param name="SourceLanguage">The language to translate from (code name).</param>
/// <param name="TargetLanguages">Code names of the languages.</param>
/// <param name="Optimisation">Optimisation (with a briefing) instead of Verification.</param>
/// <param name="Briefing">The linguist's instructions (Optimisation only).</param>
/// <param name="UserId">The editor.</param>
public sealed record ReviewQuoteRequest(IReadOnlyList<ReviewItem> Items, string SourceLanguage, IReadOnlyList<string> TargetLanguages, bool Optimisation, string Briefing, int UserId);

/// <summary>Why an item or language is left out of an order.</summary>
/// <param name="Item">The item's name, or empty for a whole language.</param>
/// <param name="Language">The language's display name, or empty for the item in every language.</param>
/// <param name="Reason">The reason.</param>
public sealed record ReviewSkip(string Item, string Language, Message Reason);

/// <summary>A quote kept until the editor confirms it (one hour, one order).</summary>
/// <param name="Token">The quote's id.</param>
/// <param name="Signature">What was quoted (<see cref="ReviewLogic.Signature"/>), to recognise the confirming click.</param>
/// <param name="Request">What was quoted.</param>
/// <param name="Quote">Prices and dates per language.</param>
/// <param name="ItemsPerLanguage">Which items go into each language's order.</param>
/// <param name="Skipped">What can't be ordered now, with the reason.</param>
public sealed record ReviewQuoteResult(string Token, string Signature, ReviewQuoteRequest Request, ReviewQuote Quote, IReadOnlyDictionary<string, IReadOnlyList<int>> ItemsPerLanguage, IReadOnlyList<ReviewSkip> Skipped);

/// <summary>
/// Reviewed translation: an AI translation checked by a Supertext linguist (Supertext's "fused" file service on API v2,
/// Verification, or Optimisation with a briefing). Per target language one Supertext order with one HTML translation
/// file holding the texts of every item (keys prefixed with the item id), so several items cost one order. The
/// delivered file is imported per item like an AI translation into a draft of that language. Supertext calls the
/// webhook when an order is delivered (public https sites); <b>Update status</b> does the same on demand.
/// See docs/DEVELOPER.md → Reviewed translation.
/// </summary>
public sealed class ReviewService(
    SettingsStore store,
    ContentLanguages languages,
    SupertextReporting reporting,
    ContentTranslator translator,
    IInfoProvider<SupertextReviewInfo> reviews,
    IInfoProvider<WebPageItemInfo> webPageItems,
    IInfoProvider<ContentItemInfo> contentItems,
    IMemoryCache cache,
    IEventLogService eventLog)
{
    private static readonly TimeSpan QuoteLifetime = TimeSpan.FromHours(1);
    private static readonly SemaphoreSlim WebhookLock = new(1, 1);

    /// <summary>The reviews of an item, newest first.</summary>
    public async Task<IReadOnlyList<SupertextReviewInfo>> ForItemAsync(int contentItemId, CancellationToken cancellationToken = default)
        => (await reviews.Get()
                .WhereEquals(nameof(SupertextReviewInfo.SupertextReviewContentItemID), contentItemId)
                .OrderByDescending(nameof(SupertextReviewInfo.SupertextReviewOrdered))
                .GetEnumerableTypedResultAsync(cancellationToken: cancellationToken))
            .ToList();

    /// <summary>
    /// Asks Supertext what reviewing the items in each language would cost and take. Items that can't be ordered in a
    /// language (a review on its way, no version in the source language, nothing to translate) are left out and listed.
    /// </summary>
    /// <exception cref="TranslationRequestException">Nothing can be ordered, or Supertext refused.</exception>
    public async Task<ReviewQuoteResult> QuoteAsync(ReviewQuoteRequest request, CancellationToken cancellationToken = default)
    {
        var briefing = ReviewLogic.Briefing(request.Briefing);
        if (request.Optimisation && briefing is null)
        {
            throw new TranslationRequestException(new Message("supertext.review.briefingrequired"));
        }
        var items = request.Items.DistinctBy(i => i.ContentItemId).ToList();
        if (items.Count == 0)
        {
            throw new TranslationRequestException(new Message("supertext.review.noitems"));
        }
        if (items.Count > ReviewLogic.MaxItems)
        {
            throw new TranslationRequestException(new Message("supertext.review.toomanyitems", ReviewLogic.MaxItems));
        }
        var sourceLanguage = await languages.ByNameAsync(request.SourceLanguage, cancellationToken)
            ?? throw new TranslationRequestException(new Message("supertext.translate.notfound"));

        var skipped = new List<ReviewSkip>();
        var sources = new List<SourceVersion>();
        foreach (var item in items)
        {
            try
            {
                sources.Add(await translator.PrepareAsync(item.ContentItemId, sourceLanguage.Language.Name, cancellationToken));
            }
            catch (TranslationRequestException e)
            {
                skipped.Add(new ReviewSkip(await ItemNameAsync(item.ContentItemId), string.Empty, e.UiMessage));
            }
        }
        var open = await OpenReviewsAsync(sources.Select(s => s.Item.ContentItemID), cancellationToken);

        reporting.OnRequest();
        var settings = store.Load();
        var client = SupertextApi.CreateClient(store.Connection(settings));
        var quotes = new List<ReviewTargetQuote>();
        var itemsPerLanguage = new Dictionary<string, IReadOnlyList<int>>(StringComparer.OrdinalIgnoreCase);
        var order = Guid.NewGuid();
        foreach (var targetName in request.TargetLanguages.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var target = await languages.ByNameAsync(targetName, cancellationToken);
            if (target is null || target.Id == sourceLanguage.Id)
            {
                continue;
            }
            var included = new List<SourceVersion>();
            foreach (var source in sources)
            {
                if (open.Contains((source.Item.ContentItemID, target.Language.Name.ToLowerInvariant())))
                {
                    skipped.Add(new ReviewSkip(source.DisplayName, target.Language.DisplayName, new Message("supertext.review.alreadyopen", target.Language.DisplayName)));
                    continue;
                }
                included.Add(source);
            }
            if (included.Count == 0)
            {
                continue;
            }
            var (sourceCode, targetCode) = Codes(sourceLanguage, target, settings);
            var file = ReviewLogic.ExportFile(order, sourceLanguage.Language.Name, target.Language.Name, sourceCode, targetCode,
                included.SelectMany(s => ReviewLogic.ItemSegments(s.Item.ContentItemID, s.Segments)));
            V2.FusedQuote quote;
            try
            {
                quote = await client.QuoteFusedFileAsync(file, ReviewLogic.FileName(order, target.Language.Name), sourceCode, targetCode,
                    Core.LanguageMapping.PolitenessFor(targetCode, settings.PolitenessOrDefault), request.Optimisation ? briefing : null, cancellationToken: cancellationToken);
            }
            catch (Exception e) when (e is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                throw Failure(e, target.Language.DisplayName);
            }
            var (price, currency) = ReviewLogic.PriceOf(quote.Prices);
            quotes.Add(new ReviewTargetQuote(target.Language.Name, target.Language.DisplayName, price, currency, quote.WordCount, quote.EstimatedDurationSeconds, quote.ServiceLabel));
            itemsPerLanguage[target.Language.Name] = included.Select(s => s.Item.ContentItemID).ToList();
        }
        if (quotes.Count == 0)
        {
            throw new TranslationRequestException(skipped.Count > 0 ? skipped[0].Reason : new Message("supertext.review.nolanguages"));
        }
        var normalized = request with { Items = items, Briefing = briefing };
        var result = new ReviewQuoteResult(
            Guid.NewGuid().ToString("N"),
            ReviewLogic.Signature(items.Select(i => i.ContentItemId), request.SourceLanguage, request.TargetLanguages, request.Optimisation),
            normalized,
            ReviewLogic.Combine(quotes, DateTime.UtcNow),
            itemsPerLanguage,
            skipped);
        cache.Set(CacheKey(result.Token), result, QuoteLifetime);
        cache.Set(UserCacheKey(request.UserId), result.Token, QuoteLifetime);
        return result;
    }

    /// <summary>A quote that is still valid, or null.</summary>
    public ReviewQuoteResult Quote(string token)
        => !string.IsNullOrEmpty(token) && cache.TryGetValue(CacheKey(token), out ReviewQuoteResult result) ? result : null;

    /// <summary>The user's latest quote if it is still valid and for exactly this signature (the confirming click), else null.</summary>
    public ReviewQuoteResult PendingQuote(int userId, string signature)
        => cache.TryGetValue(UserCacheKey(userId), out string token) && Quote(token) is { } quote && quote.Signature == signature ? quote : null;

    /// <summary>
    /// Orders a quote (once: the quote is removed). Per language one Supertext order with every included item, and one
    /// <see cref="SupertextReviewInfo"/> per item and language. The briefing may have been edited after the quote
    /// (Optimisation only). Registers the webhook when <paramref name="siteUrl"/> is public.
    /// </summary>
    /// <exception cref="TranslationRequestException">The quote expired, or nothing could be ordered.</exception>
    public async Task<IReadOnlyList<SupertextReviewInfo>> PlaceAsync(string token, string briefing, string siteUrl, CancellationToken cancellationToken = default)
    {
        var quote = Quote(token) ?? throw new TranslationRequestException(new Message("supertext.review.quoteexpired"));
        cache.Remove(CacheKey(token));
        var request = quote.Request;
        var finalBriefing = request.Optimisation ? ReviewLogic.Briefing(briefing) ?? request.Briefing : null;
        if (request.Optimisation && finalBriefing is null)
        {
            throw new TranslationRequestException(new Message("supertext.review.briefingrequired"));
        }
        var sourceLanguage = await languages.ByNameAsync(request.SourceLanguage, cancellationToken)
            ?? throw new TranslationRequestException(new Message("supertext.translate.notfound"));
        var webPages = request.Items.Where(i => i.WebPage is not null).ToDictionary(i => i.ContentItemId, i => i.WebPage);

        var settings = store.Load();
        var client = SupertextApi.CreateClient(store.Connection(settings));
        var sources = new Dictionary<int, SourceVersion>();
        var placed = new List<SupertextReviewInfo>();
        Exception firstError = null;
        string firstErrorLanguage = null;
        var order = Guid.NewGuid();
        foreach (var target in quote.Quote.Targets)
        {
            var language = await languages.ByNameAsync(target.Language, cancellationToken);
            if (language is null || !quote.ItemsPerLanguage.TryGetValue(target.Language, out var itemIds))
            {
                continue;
            }
            var included = new List<SourceVersion>();
            foreach (var id in itemIds)
            {
                if (!sources.TryGetValue(id, out var source))
                {
                    try
                    {
                        source = await translator.PrepareAsync(id, sourceLanguage.Language.Name, cancellationToken);
                    }
                    catch (TranslationRequestException)
                    {
                        continue;
                    }
                    sources[id] = source;
                }
                included.Add(source);
            }
            if (included.Count == 0)
            {
                continue;
            }
            var (sourceCode, targetCode) = Codes(sourceLanguage, language, settings);
            var file = ReviewLogic.ExportFile(order, sourceLanguage.Language.Name, language.Language.Name, sourceCode, targetCode,
                included.SelectMany(s => ReviewLogic.ItemSegments(s.Item.ContentItemID, s.Segments)));
            V2.FusedOrder supertextOrder;
            try
            {
                supertextOrder = await client.OrderFusedFileAsync(file, ReviewLogic.FileName(order, language.Language.Name), sourceCode, targetCode,
                    Core.LanguageMapping.PolitenessFor(targetCode, settings.PolitenessOrDefault), finalBriefing, cancellationToken: cancellationToken);
            }
            catch (Exception e) when (e is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                firstError ??= e;
                firstErrorLanguage ??= language.Language.DisplayName;
                continue;
            }
            var now = DateTime.Now;
            var first = true;
            foreach (var source in included)
            {
                var webPage = webPages.TryGetValue(source.Item.ContentItemID, out var known) ? known : await WebPageOfAsync(source.Item.ContentItemID, cancellationToken);
                var review = new SupertextReviewInfo
                {
                    SupertextReviewGuid = Guid.NewGuid(),
                    SupertextReviewOrderGuid = order,
                    SupertextReviewOrderItems = included.Count,
                    SupertextReviewTranslationID = supertextOrder.TranslationId,
                    SupertextReviewContentItemID = source.Item.ContentItemID,
                    SupertextReviewWebPageItemID = webPage?.WebPageItemId ?? 0,
                    SupertextReviewWebsiteChannelID = webPage?.WebsiteChannelId ?? 0,
                    SupertextReviewItemName = Cut(source.DisplayName, 200),
                    SupertextReviewSourceLanguage = sourceLanguage.Language.Name,
                    SupertextReviewTargetLanguage = language.Language.Name,
                    SupertextReviewStatus = SupertextReviewInfo.StatusInProgress,
                    SupertextReviewService = Cut(supertextOrder.ServiceLabel ?? target.ServiceLabel, 100),
                    SupertextReviewPrice = first ? target.Price : 0,
                    SupertextReviewCurrency = target.Currency,
                    SupertextReviewWords = first ? target.Words : 0,
                    SupertextReviewUserID = request.UserId,
                    SupertextReviewOrdered = now,
                    SupertextReviewDue = now.AddSeconds(Math.Max(0, target.Seconds)),
                };
                reviews.Set(review);
                placed.Add(review);
                first = false;
            }
        }
        if (placed.Count == 0 && firstError is not null)
        {
            throw Failure(firstError, firstErrorLanguage);
        }
        if (placed.Count == 0)
        {
            throw new TranslationRequestException(new Message("supertext.review.noitems"));
        }
        if (firstError is not null)
        {
            eventLog.LogException(nameof(ReviewService), "ORDER", firstError, additionalMessage: firstErrorLanguage);
        }
        await EnsureWebhookAsync(client, siteUrl, cancellationToken);
        return placed;
    }

    /// <summary>
    /// Asks Supertext for the status of the order a review belongs to and writes a delivered file into a draft of the
    /// target language for every item of that order not written yet (once per item). Returns the review, updated.
    /// </summary>
    public async Task<SupertextReviewInfo> CheckAsync(SupertextReviewInfo review, CancellationToken cancellationToken = default)
    {
        if (review is null || string.IsNullOrEmpty(review.SupertextReviewTranslationID))
        {
            return review;
        }
        await CheckOrderAsync(review.SupertextReviewTranslationID, cancellationToken);
        return await reviews.GetAsync(review.SupertextReviewID, cancellationToken) ?? review;
    }

    /// <summary>Checks one Supertext order (the webhook's <c>translation_id</c>) and writes its items.</summary>
    public async Task CheckOrderAsync(string translationId, CancellationToken cancellationToken = default)
    {
        var rows = (await reviews.Get()
                .WhereEquals(nameof(SupertextReviewInfo.SupertextReviewTranslationID), translationId)
                .GetEnumerableTypedResultAsync(cancellationToken: cancellationToken))
            .Where(r => r.SupertextReviewStatus != SupertextReviewInfo.StatusWritten)
            .ToList();
        if (rows.Count == 0)
        {
            return;
        }
        var client = SupertextApi.CreateClient(store.Connection(store.Load()));
        try
        {
            var status = await client.GetFusedFileStatusAsync(translationId, cancellationToken);
            if (status.Status == "failed")
            {
                foreach (var row in rows)
                {
                    Fail(row, string.IsNullOrWhiteSpace(status.Error) ? "Supertext reported that the review failed." : status.Error);
                }
                return;
            }
            if (status.Status != "completed")
            {
                return;
            }
            var file = await client.DownloadFusedFileAsync(translationId, cancellationToken);
            if (file is null)
            {
                return;
            }
            TranslationFile translationFile;
            try
            {
                var first = rows[0];
                translationFile = ReviewLogic.ReadFile(file.Content, ReviewLogic.Reference(first.SupertextReviewOrderGuid, first.SupertextReviewSourceLanguage, first.SupertextReviewTargetLanguage));
            }
            catch (TranslationFileException e)
            {
                foreach (var row in rows)
                {
                    Fail(row, "The delivered file couldn't be read: " + e.Message);
                }
                return;
            }
            foreach (var row in rows)
            {
                await WriteBackAsync(row, translationFile, cancellationToken);
            }
        }
        catch (Exception e) when (e is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            if (SupertextApi.ErrorCode(e) is null)
            {
                eventLog.LogException(nameof(ReviewService), "CHECK", e);
            }
            foreach (var row in rows)
            {
                row.SupertextReviewError = Cut(SupertextApi.ErrorCode(e) is { } code ? code + ": " + e.Message : e.Message, 2000);
                reviews.Set(row);
            }
        }
    }

    /// <summary>Checks every review still on its way (the History page's <b>Update status</b> for all).</summary>
    public async Task<int> CheckOpenAsync(CancellationToken cancellationToken = default)
    {
        var ids = (await reviews.Get()
                .WhereNotEquals(nameof(SupertextReviewInfo.SupertextReviewStatus), SupertextReviewInfo.StatusWritten)
                .Column(nameof(SupertextReviewInfo.SupertextReviewTranslationID))
                .GetEnumerableTypedResultAsync(cancellationToken: cancellationToken))
            .Select(r => r.SupertextReviewTranslationID)
            .Where(id => !string.IsNullOrEmpty(id))
            .Distinct()
            .ToList();
        foreach (var id in ids)
        {
            await CheckOrderAsync(id, cancellationToken);
        }
        return ids.Count;
    }

    /// <summary>
    /// A webhook delivery: verifies the signature with the stored secret and checks the order it names. Returns the
    /// HTTP status to answer: 204 done, 400 bad signature or body, 404 no webhook registered.
    /// </summary>
    public async Task<int> HandleWebhookAsync(IEnumerable<KeyValuePair<string, string>> headers, string rawBody, CancellationToken cancellationToken = default)
    {
        var secret = store.UnprotectWebhookSecret(store.Load().ProtectedReviewWebhookSecret);
        if (string.IsNullOrEmpty(secret))
        {
            return 404;
        }
        V2.WebhookEvent webhookEvent;
        try
        {
            webhookEvent = V2.Webhooks.Verify(secret, headers, rawBody);
        }
        catch (Exception)
        {
            return 400;
        }
        if ((webhookEvent.Type == V2.WebhookEventTypes.FusedFileCompleted || webhookEvent.Type == V2.WebhookEventTypes.FusedFileFailed)
            && webhookEvent.Data.ValueKind == JsonValueKind.Object
            && webhookEvent.Data.TryGetProperty("translation_id", out var id)
            && id.ValueKind == JsonValueKind.String)
        {
            // The event is only a hint: status and file come from Supertext, as with Update status.
            await CheckOrderAsync(id.GetString(), cancellationToken);
        }
        return 204;
    }

    private async Task WriteBackAsync(SupertextReviewInfo review, TranslationFile file, CancellationToken cancellationToken)
    {
        SourceVersion source;
        try
        {
            source = await translator.PrepareAsync(review.SupertextReviewContentItemID, review.SupertextReviewSourceLanguage, cancellationToken);
        }
        catch (TranslationRequestException)
        {
            Fail(review, "The item or its source language version no longer exists.");
            return;
        }
        var target = await languages.ByNameAsync(review.SupertextReviewTargetLanguage, cancellationToken);
        if (target is null)
        {
            Fail(review, "The target language no longer exists.");
            return;
        }
        var (texts, leftOut) = ReviewLogic.ImportItem(file, review.SupertextReviewContentItemID, source.Segments);
        if (texts.Count == 0)
        {
            Fail(review, "The delivered file has no usable translation for this item.");
            return;
        }
        var webPage = review.SupertextReviewWebPageItemID > 0 ? new WebPageRef(review.SupertextReviewWebPageItemID, review.SupertextReviewWebsiteChannelID) : null;
        var result = await translator.WriteAsync(source, target, texts, review.SupertextReviewUserID, webPage, cancellationToken);
        if (result.Outcome is TranslationOutcome.Created or TranslationOutcome.Updated)
        {
            review.SupertextReviewStatus = SupertextReviewInfo.StatusWritten;
            review.SupertextReviewWritten = DateTime.Now;
            review.SupertextReviewError = leftOut > 0 ? $"{leftOut} text(s) were left out (markup the source doesn't have, or no translation)." : string.Empty;
            reviews.Set(review);
        }
        else
        {
            Fail(review, "Xperience couldn't save the draft. Details are in the event log; Update status tries again.");
        }
    }

    /// <summary>(item id, target language lowercase) of every review still on its way.</summary>
    private async Task<HashSet<(int, string)>> OpenReviewsAsync(IEnumerable<int> itemIds, CancellationToken cancellationToken)
    {
        var ids = itemIds.ToList();
        if (ids.Count == 0)
        {
            return [];
        }
        return (await reviews.Get()
                .WhereIn(nameof(SupertextReviewInfo.SupertextReviewContentItemID), ids)
                .WhereEquals(nameof(SupertextReviewInfo.SupertextReviewStatus), SupertextReviewInfo.StatusInProgress)
                .GetEnumerableTypedResultAsync(cancellationToken: cancellationToken))
            .Select(r => (r.SupertextReviewContentItemID, r.SupertextReviewTargetLanguage.ToLowerInvariant()))
            .ToHashSet();
    }

    /// <summary>The web page a content item is, if it is one (pages are written as pages, with their URL).</summary>
    private async Task<WebPageRef> WebPageOfAsync(int contentItemId, CancellationToken cancellationToken)
    {
        var page = (await webPageItems.Get()
                .WhereEquals(nameof(WebPageItemInfo.WebPageItemContentItemID), contentItemId)
                .TopN(1)
                .GetEnumerableTypedResultAsync(cancellationToken: cancellationToken))
            .FirstOrDefault();
        return page is null ? null : new WebPageRef(page.WebPageItemID, page.WebPageItemWebsiteChannelID);
    }

    private async Task<string> ItemNameAsync(int contentItemId)
    {
        var item = await contentItems.GetAsync(contentItemId);
        return item?.ContentItemName ?? contentItemId.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Registers Supertext's webhook for delivered reviews once per site address and API key (public https only).
    /// A new address or key registers a new one; the old one is deleted when it belongs to the same key. Never fails an order.
    /// </summary>
    private async Task EnsureWebhookAsync(V2.SupertextClient client, string siteUrl, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(siteUrl) || !ReviewLogic.IsPublicUrl(siteUrl))
        {
            return;
        }
        await WebhookLock.WaitAsync(cancellationToken);
        try
        {
            var settings = store.Load();
            var url = ReviewLogic.WebhookUrl(siteUrl);
            var keyTag = ReviewLogic.KeyTag(store.ApiKeyInEffect(settings));
            var secretReadable = store.UnprotectWebhookSecret(settings.ProtectedReviewWebhookSecret).Length > 0;
            if (secretReadable && settings.ReviewWebhookUrl == url && settings.ReviewWebhookKeyTag == keyTag)
            {
                return;
            }
            if (!string.IsNullOrEmpty(settings.ReviewWebhookId) && settings.ReviewWebhookKeyTag == keyTag)
            {
                try
                {
                    await client.DeleteWebhookAsync(settings.ReviewWebhookId, cancellationToken);
                }
                catch (Exception)
                {
                    // Already gone: a new one is registered anyway.
                }
            }
            var webhook = await client.CreateWebhookAsync(url, ReviewLogic.WebhookEvents, "Xperience by Kentico (Supertext.Kentico.Xperience.Translation)", cancellationToken);
            await store.UpdateAsync(s =>
            {
                s.ReviewWebhookId = webhook.Id;
                s.ReviewWebhookUrl = url;
                s.ReviewWebhookKeyTag = keyTag;
                s.ProtectedReviewWebhookSecret = store.ProtectWebhookSecret(webhook.Secret);
            });
        }
        catch (Exception e) when (e is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            eventLog.LogWarning(nameof(ReviewService), "WEBHOOK", "The webhook for reviewed translations couldn't be registered; use Update status. " + e.Message);
        }
        finally
        {
            WebhookLock.Release();
        }
    }

    private static (string Source, string Target) Codes(ContentLanguageEntry source, ContentLanguageEntry target, SupertextSettings settings)
        => (Core.LanguageMapping.Source(source.Language, settings.LanguageMapping), Core.LanguageMapping.Target(target.Language, settings.LanguageMapping));

    private TranslationRequestException Failure(Exception e, string language)
    {
        if (SupertextApi.ErrorCode(e) == "authentication_failure")
        {
            reporting.AuthenticationFailed(SupertextApi.HttpStatus(e));
        }
        if (SupertextApi.ErrorCode(e) is null)
        {
            eventLog.LogException(nameof(ReviewService), "SUPERTEXT", e);
        }
        return new TranslationRequestException(Messages.ForError(e, language));
    }

    private void Fail(SupertextReviewInfo review, string error)
    {
        review.SupertextReviewStatus = SupertextReviewInfo.StatusFailed;
        review.SupertextReviewError = Cut(error, 2000);
        reviews.Set(review);
    }

    private static string CacheKey(string token) => "supertext-review-quote:" + token;

    private static string UserCacheKey(int userId) => "supertext-review-quote-user:" + userId.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static string Cut(string value, int length) => string.IsNullOrEmpty(value) || value.Length <= length ? value ?? string.Empty : value[..length];
}
