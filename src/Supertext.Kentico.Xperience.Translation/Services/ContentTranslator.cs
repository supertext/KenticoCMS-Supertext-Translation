using CMS.Base;
using CMS.ContentEngine;
using CMS.ContentEngine.Internal;
using CMS.Core;
using CMS.DataEngine;
using CMS.FormEngine;
using CMS.Helpers;
using CMS.Websites;
using Supertext.Kentico.Xperience.Translation.Core;

namespace Supertext.Kentico.Xperience.Translation.Services;

/// <summary>What happened to one target language.</summary>
public enum TranslationOutcome
{
    /// <summary>A new language version was created as a draft.</summary>
    Created,

    /// <summary>The existing language version got a draft with the translated texts.</summary>
    Updated,

    /// <summary>The language version exists and overwriting wasn't chosen.</summary>
    Skipped,

    /// <summary>Supertext couldn't translate (see <see cref="LanguageResult.Message"/>).</summary>
    Failed,

    /// <summary>The translation came back but Xperience didn't save it.</summary>
    NotSaved,
}

/// <summary>The result for one target language.</summary>
/// <param name="Language">The target language's display name.</param>
/// <param name="Outcome">What happened.</param>
/// <param name="Texts">How many texts were translated.</param>
/// <param name="Message">For <see cref="TranslationOutcome.Failed"/>: why.</param>
/// <param name="Shortened">How many plain-text values were cut to fit their field.</param>
public sealed record LanguageResult(string Language, TranslationOutcome Outcome, int Texts = 0, Message Message = null, int Shortened = 0);

/// <summary>What to translate.</summary>
/// <param name="ContentItemId">The content item (reusable item, web page or headless item).</param>
/// <param name="SourceLanguage">The language version to translate from (the one the editor has open).</param>
/// <param name="TargetLanguages">Code names of the languages to translate into.</param>
/// <param name="Overwrite">Replace the translated texts of existing language versions (in a new draft).</param>
/// <param name="UserId">The editor (recorded as the author of the drafts).</param>
/// <param name="WebPage">For web pages: the page and its channel, so the language version is created as a page with its URL.</param>
public sealed record TranslationRequest(int ContentItemId, string SourceLanguage, IReadOnlyList<string> TargetLanguages, bool Overwrite, int UserId, WebPageRef WebPage = null);

/// <summary>A web page: its <c>WebPageItemID</c> and website channel.</summary>
public sealed record WebPageRef(int WebPageItemId, int WebsiteChannelId);

/// <summary>Thrown for a request the package can't do at all (no item, no texts, unknown source language).</summary>
public sealed class TranslationRequestException(Message message) : Exception(message.Key)
{
    public Message UiMessage { get; } = message;
}

/// <summary>
/// Translates one content item into other languages with Supertext and writes the results as drafts:
/// <list type="number">
/// <item>reads the source language version's latest data (the draft if there is one) and its display name;</item>
/// <item>collects the translatable fields (<see cref="TranslatableFields"/>: text, long text and rich text with
/// <b>Include in translation</b> on, the same switch AIRA uses);</item>
/// <item>per target language: translates them (Supertext API v2) and either creates the language version as a
/// draft (all other fields copied from the source, assets included) or, with <b>Overwrite</b>, puts the
/// translated texts into a new draft of the existing version. Nothing is ever published.</item>
/// </list>
/// Languages are done one after the other (Supertext rate-limits requests per key).
/// </summary>
public sealed class ContentTranslator(
    SettingsStore store,
    ContentLanguages languages,
    SupertextReporting reporting,
    IInfoProvider<ContentItemInfo> contentItemProvider,
    IInfoProvider<ContentItemLanguageMetadataInfo> languageMetadataProvider,
    IContentItemDataInfoRetriever dataRetriever,
    IContentItemManagerFactory contentItemManagerFactory,
    IWebPageManagerFactory webPageManagerFactory,
    IContentItemAssetPathProvider assetPathProvider,
    IEventLogService eventLog)
{
    /// <summary>Translates; one result per target language (the source language itself is left out).</summary>
    /// <exception cref="TranslationRequestException">The item, its source version or translatable texts are missing.</exception>
    public async Task<IReadOnlyList<LanguageResult>> TranslateAsync(TranslationRequest request, CancellationToken cancellationToken = default)
    {
        var item = await contentItemProvider.GetAsync(request.ContentItemId, cancellationToken)
            ?? throw new TranslationRequestException(new Message("supertext.translate.notfound"));
        if (item.ContentItemContentTypeID <= 0)
        {
            throw new TranslationRequestException(new Message("supertext.translate.folder"));
        }
        var source = await languages.ByNameAsync(request.SourceLanguage, cancellationToken)
            ?? throw new TranslationRequestException(new Message("supertext.translate.notfound"));
        var sourceMetadata = await LanguageMetadataAsync(item.ContentItemID, source.Id, cancellationToken)
            ?? throw new TranslationRequestException(new Message("supertext.translate.notinlanguage", source.Language.DisplayName));

        var formFields = FormFields(item.ContentItemContentTypeID);
        var sourceData = await dataRetriever.GetContentItemData(item, source.Id, isLatest: true, cancellationToken);
        var values = formFields.ToDictionary(f => f.Name, f => ContentItemDataConverter.ConvertToSystemType(f, sourceData.GetValue(f.Name)), StringComparer.OrdinalIgnoreCase);
        var definitions = formFields.Select(Definition).ToList();
        var segments = TranslatableFields.Segments(sourceMetadata.ContentItemLanguageMetadataDisplayName, definitions, values);
        if (!segments.Any(s => s.Key != TranslatableFields.DisplayNameKey))
        {
            throw new TranslationRequestException(new Message("supertext.translate.notranslatable"));
        }

        reporting.OnRequest();
        var settings = store.Load();
        var client = SupertextApi.CreateClient(store.Connection(settings));
        var results = new List<LanguageResult>();
        foreach (var targetName in request.TargetLanguages.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var target = await languages.ByNameAsync(targetName, cancellationToken);
            if (target is null || target.Id == source.Id)
            {
                continue;
            }
            var existing = await LanguageMetadataAsync(item.ContentItemID, target.Id, cancellationToken);
            if (existing is not null && !request.Overwrite)
            {
                results.Add(new LanguageResult(target.Language.DisplayName, TranslationOutcome.Skipped));
                continue;
            }

            IReadOnlyDictionary<string, string> translated;
            try
            {
                translated = await SupertextApi.TranslateAsync(
                    client,
                    segments,
                    Core.LanguageMapping.Source(source.Language, settings.LanguageMapping),
                    Core.LanguageMapping.Target(target.Language, settings.LanguageMapping),
                    settings.PolitenessOrDefault,
                    cancellationToken);
            }
            catch (Exception e) when (e is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                if (SupertextApi.ErrorCode(e) == "authentication_failure")
                {
                    reporting.AuthenticationFailed(SupertextApi.HttpStatus(e));
                }
                if (SupertextApi.ErrorCode(e) is null)
                {
                    eventLog.LogException(nameof(ContentTranslator), "TRANSLATE", e);
                }
                results.Add(new LanguageResult(target.Language.DisplayName, TranslationOutcome.Failed, Message: Messages.ForError(e, target.Language.DisplayName)));
                continue;
            }

            var texts = segments.Count(s => s.Key != TranslatableFields.DisplayNameKey);
            var displayName = TranslatableFields.DisplayName(
                translated.TryGetValue(TranslatableFields.DisplayNameKey, out var name) ? name : null,
                sourceMetadata.ContentItemLanguageMetadataDisplayName);
            var shortened = 0;
            var translatedData = new ContentItemData();
            foreach (var definition in definitions)
            {
                if (translated.TryGetValue(definition.Name, out var value) && definition.Name != TranslatableFields.DisplayNameKey)
                {
                    var isHtml = string.Equals(definition.DataType, TranslatableFields.RichTextDataType, StringComparison.OrdinalIgnoreCase);
                    var fitted = TranslatableFields.FitToSize(value, definition.Size, isHtml);
                    if (!ReferenceEquals(fitted, value) && fitted != value)
                    {
                        shortened++;
                    }
                    translatedData.SetValue(definition.Name, fitted);
                }
            }

            try
            {
                bool saved;
                if (existing is null)
                {
                    var data = CopyForNewVariant(item.ContentItemGUID, formFields, values);
                    foreach (var definition in definitions)
                    {
                        if (translatedData.TryGetValue<object>(definition.Name, out var value))
                        {
                            data.SetValue(definition.Name, value);
                        }
                    }
                    saved = await CreateVariantAsync(request, item.ContentItemID, target.Language.Name, displayName, data, cancellationToken);
                }
                else
                {
                    saved = await UpdateVariantAsync(request, item.ContentItemID, target.Language.Name, displayName, translatedData, cancellationToken);
                }
                results.Add(new LanguageResult(
                    target.Language.DisplayName,
                    saved ? existing is null ? TranslationOutcome.Created : TranslationOutcome.Updated : TranslationOutcome.NotSaved,
                    texts,
                    Shortened: shortened));
            }
            catch (Exception e) when (e is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                eventLog.LogException(nameof(ContentTranslator), "SAVE", e);
                results.Add(new LanguageResult(target.Language.DisplayName, TranslationOutcome.NotSaved, texts));
            }
        }
        return results;
    }

    /// <summary>The content type's fields (with reusable field schemas), in form order.</summary>
    private static List<FormFieldInfo> FormFields(int contentTypeId)
    {
        var className = DataClassInfoProvider.GetDataClassInfo(contentTypeId)?.ClassName
            ?? throw new TranslationRequestException(new Message("supertext.translate.notfound"));
        var form = FormHelper.GetFormInfo(ReusableFieldSchemaUtils.GetPrefixedContentTypeName(className), false);
        return form.GetFields(true, false, true, false, false).ToList();
    }

    /// <summary>How <see cref="TranslatableFields"/> sees a form field.</summary>
    private static FieldDefinition Definition(FormFieldInfo field)
        => new(
            field.Name,
            field.DataType,
            field.Settings?["controlname"] as string ?? string.Empty,
            ValidationHelper.GetBoolean(field.GetPropertyValue(FormFieldPropertyEnum.IncludeInTranslation), true),
            string.Equals(field.DataType, "text", StringComparison.OrdinalIgnoreCase) ? field.Size : 0);

    private async Task<ContentItemLanguageMetadataInfo> LanguageMetadataAsync(int contentItemId, int languageId, CancellationToken cancellationToken)
        => (await languageMetadataProvider.Get()
            .WhereEquals(nameof(ContentItemLanguageMetadataInfo.ContentItemLanguageMetadataContentItemID), contentItemId)
            .WhereEquals(nameof(ContentItemLanguageMetadataInfo.ContentItemLanguageMetadataContentLanguageID), languageId)
            .TopN(1)
            .GetEnumerableTypedResultAsync(cancellationToken: cancellationToken))
            .FirstOrDefault();

    /// <summary>
    /// All field values for a new language version, as AIRA's translation prepares them: assets point to the
    /// source's files with new identifiers, so the new version gets its own copy.
    /// </summary>
    private ContentItemData CopyForNewVariant(Guid contentItemGuid, IEnumerable<FormFieldInfo> formFields, IReadOnlyDictionary<string, object> values)
    {
        var data = new ContentItemData();
        foreach (var field in formFields)
        {
            values.TryGetValue(field.Name, out var value);
            if (string.Equals(field.DataType, "contentitemasset", StringComparison.OrdinalIgnoreCase))
            {
                if (value is ContentItemAssetMetadata asset)
                {
                    var fileSource = new ContentItemAssetFileSource(assetPathProvider.GetFileLocation(asset, contentItemGuid, field.Guid), false);
                    var copy = new ContentItemAssetMetadataWithSource(fileSource, asset)
                    {
                        Identifier = Guid.NewGuid(),
                    };
                    data.SetValue(field.Name, copy);
                }
                continue;
            }
            data.SetValue(field.Name, value);
        }
        return data;
    }

    private async Task<bool> CreateVariantAsync(TranslationRequest request, int contentItemId, string languageName, string displayName, ContentItemData data, CancellationToken cancellationToken)
    {
        if (request.WebPage is not null)
        {
            var pages = webPageManagerFactory.Create(request.WebPage.WebsiteChannelId, request.UserId);
            return await pages.TryCreateLanguageVariant(new CMS.Websites.CreateLanguageVariantParameters(request.WebPage.WebPageItemId, languageName, displayName, data), cancellationToken);
        }
        var items = contentItemManagerFactory.Create(request.UserId);
        return await items.TryCreateLanguageVariant(new CMS.ContentEngine.CreateLanguageVariantParameters(contentItemId, displayName, languageName), data, cancellationToken);
    }

    private async Task<bool> UpdateVariantAsync(TranslationRequest request, int contentItemId, string languageName, string displayName, ContentItemData data, CancellationToken cancellationToken)
    {
        if (request.WebPage is not null)
        {
            var pages = webPageManagerFactory.Create(request.WebPage.WebsiteChannelId, request.UserId);
            // A published or unpublished version gets a new draft first; an existing draft is updated as it is.
            await pages.TryCreateDraft(request.WebPage.WebPageItemId, languageName, cancellationToken);
            if (!await pages.TryUpdateDraft(request.WebPage.WebPageItemId, languageName, new UpdateDraftData(data), cancellationToken))
            {
                return false;
            }
            var pageMetadata = await pages.GetContentItemLanguageMetadata(request.WebPage.WebPageItemId, languageName, cancellationToken);
            if (pageMetadata is not null && pageMetadata.DisplayName != displayName)
            {
                pageMetadata.DisplayName = displayName;
                await pages.UpdateLanguageMetadata(pageMetadata, cancellationToken);
            }
            return true;
        }
        var items = contentItemManagerFactory.Create(request.UserId);
        await items.TryCreateDraft(contentItemId, languageName, cancellationToken);
        if (!await items.TryUpdateDraft(contentItemId, languageName, data, cancellationToken))
        {
            return false;
        }
        var metadata = await items.GetContentItemLanguageMetadata(contentItemId, languageName, cancellationToken);
        if (metadata is not null && metadata.DisplayName != displayName)
        {
            metadata.DisplayName = displayName;
            await items.UpdateLanguageMetadata(metadata, cancellationToken);
        }
        return true;
    }
}
