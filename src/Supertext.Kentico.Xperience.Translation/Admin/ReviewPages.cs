using System.Globalization;
using System.Net;
using CMS.ContentEngine;
using CMS.ContentEngine.Internal;
using CMS.Core;
using CMS.DataEngine;
using CMS.Membership;
using Kentico.Xperience.Admin.Base;
using Kentico.Xperience.Admin.Base.Authentication;
using Kentico.Xperience.Admin.Base.FormAnnotations;
using Kentico.Xperience.Admin.Base.Forms;
using Kentico.Xperience.Admin.Base.Forms.Internal;
using Kentico.Xperience.Admin.Base.UIPages;
using Kentico.Xperience.Admin.Websites;
using Kentico.Xperience.Admin.Websites.UIPages;
using Microsoft.AspNetCore.Http;
using Supertext.Kentico.Xperience.Translation.Admin;
using Supertext.Kentico.Xperience.Translation.Core;
using Supertext.Kentico.Xperience.Translation.Reviews;
using Supertext.Kentico.Xperience.Translation.Services;
using AdminLoadDataSettings = Kentico.Xperience.Admin.Base.LoadDataSettings;

[assembly: UIPage(
    parentType: typeof(ContentItemEditSection),
    slug: "supertext-review",
    uiPageType: typeof(ContentItemReviewTab),
    name: "{$supertext.review.tab$}",
    templateName: TemplateNames.EDIT,
    order: 260)]

[assembly: UIPage(
    parentType: typeof(WebPageLayout),
    slug: "supertext-review",
    uiPageType: typeof(WebPageReviewTab),
    name: "{$supertext.review.tab$}",
    templateName: TemplateNames.EDIT,
    order: 460,
    Icon = Icons.UserCheckbox)]

[assembly: UIPage(
    parentType: typeof(SupertextApplication),
    slug: "reviews",
    uiPageType: typeof(ReviewHistoryList),
    name: "{$supertext.review.page$}",
    templateName: TemplateNames.LISTING,
    order: 300)]

[assembly: UIPage(
    parentType: typeof(ReviewHistoryList),
    slug: "order",
    uiPageType: typeof(ReviewBulkOrder),
    name: "{$supertext.review.bulk.page$}",
    templateName: TemplateNames.EDIT,
    order: UIPageOrder.NoOrder)]

namespace Supertext.Kentico.Xperience.Translation.Admin;

/// <summary>The <b>Supertext review</b> tab's form.</summary>
public sealed class ReviewOrderModel
{
    [TextWithLabelComponent(Label = "{$supertext.translate.source.label$}", Order = 1)]
    public string Source { get; set; }

    [GeneralSelectorComponent(typeof(TargetLanguagesProvider), Label = "{$supertext.translate.targets.label$}", ExplanationText = "{$supertext.review.targets.explanation$}", Order = 2)]
    public IEnumerable<string> TargetLanguages { get; set; } = [];

    [CheckBoxComponent(Label = "{$supertext.review.optimisation.label$}", ExplanationText = "{$supertext.review.optimisation.explanation$}", Order = 3)]
    public bool Optimisation { get; set; }

    [TextAreaComponent(Label = "{$supertext.review.briefing.label$}", ExplanationText = "{$supertext.review.briefing.explanation$}", Order = 4)]
    [VisibleIfTrue(nameof(Optimisation))]
    public string Briefing { get; set; }
}

/// <summary>The bulk order form: several Content hub items, one source language.</summary>
public sealed class ReviewBulkModel
{
    [ContentItemSelectorComponent(typeof(ReusableContentTypesFilter), Label = "{$supertext.review.bulk.items.label$}", ExplanationText = "{$supertext.review.bulk.items.explanation$}", MaximumItems = ReviewLogic.MaxItems, AllowContentItemCreation = false, Order = 1)]
    public IEnumerable<ContentItemReference> Items { get; set; } = [];

    [DropDownComponent(Label = "{$supertext.translate.source.label$}", DataProviderType = typeof(SourceLanguageOptionsProvider), Order = 2)]
    public string SourceLanguage { get; set; }

    [GeneralSelectorComponent(typeof(TargetLanguagesProvider), Label = "{$supertext.translate.targets.label$}", ExplanationText = "{$supertext.review.targets.explanation$}", Order = 3)]
    public IEnumerable<string> TargetLanguages { get; set; } = [];

    [CheckBoxComponent(Label = "{$supertext.review.optimisation.label$}", ExplanationText = "{$supertext.review.optimisation.explanation$}", Order = 4)]
    public bool Optimisation { get; set; }

    [TextAreaComponent(Label = "{$supertext.review.briefing.label$}", ExplanationText = "{$supertext.review.briefing.explanation$}", Order = 5)]
    [VisibleIfTrue(nameof(Optimisation))]
    public string Briefing { get; set; }
}

/// <summary>Every reusable content type (the Content hub's items), for the bulk order's item selector.</summary>
public sealed class ReusableContentTypesFilter : IContentTypesFilter
{
    public IEnumerable<Guid> AllowedContentTypeIdentifiers
        => DataClassInfoProvider.GetClasses()
            .WhereEquals(nameof(DataClassInfo.ClassContentTypeType), ClassContentTypeType.REUSABLE)
            .Column(nameof(DataClassInfo.ClassGUID))
            .GetEnumerableTypedResult()
            .Select(c => c.ClassGUID)
            .ToList();
}

/// <summary>The content languages, for the bulk order's source language (the default language first).</summary>
public sealed class SourceLanguageOptionsProvider(ContentLanguages languages) : IDropDownOptionsProvider
{
    public async Task<IEnumerable<DropDownOptionItem>> GetOptionItems()
        => (await languages.AllAsync())
            .OrderByDescending(l => l.IsDefault)
            .Select(l => new DropDownOptionItem { Value = l.Language.Name, Text = l.Language.DisplayName })
            .ToList();
}

/// <summary>
/// The two clicks of an order, shared by the item tabs and the bulk order: the first click asks Supertext for the price
/// and delivery date (nothing is ordered), the same click again within an hour, with the same items, languages and
/// service, places the order.
/// </summary>
public sealed class ReviewOrderFlow(ReviewService reviews, SettingsStore store, IHttpContextAccessor http, ILocalizationService localization)
{
    /// <summary>Quotes, or orders a pending quote with the same signature; adds the messages to <paramref name="response"/>.</summary>
    public async Task SubmitAsync(ReviewQuoteRequest request, ICommandResponse response)
    {
        var signature = ReviewLogic.Signature(request.Items.Select(i => i.ContentItemId), request.SourceLanguage, request.TargetLanguages, request.Optimisation);
        var pending = reviews.PendingQuote(request.UserId, signature);
        if (pending is null)
        {
            var quote = await reviews.QuoteAsync(request);
            foreach (var target in quote.Quote.Targets)
            {
                response.AddInfoMessage(Format("supertext.review.quote.language", target.DisplayName, ReviewLogic.FormatPrice(target.Price, target.Currency), target.Words, Date(DateTime.UtcNow.AddSeconds(target.Seconds))));
            }
            AddSkipped(quote.Skipped, response);
            response.AddWarningMessage(Format("supertext.review.quote.total", Format(request.Optimisation ? "supertext.review.service.optimised" : "supertext.review.service.expert"), ReviewLogic.FormatPrice(quote.Quote.Total, quote.Quote.Currency), Date(quote.Quote.Due)));
            return;
        }
        var placed = await reviews.PlaceAsync(pending.Token, request.Briefing, SiteUrl());
        var languageNames = pending.Quote.Targets.Where(t => placed.Any(p => string.Equals(p.SupertextReviewTargetLanguage, t.Language, StringComparison.OrdinalIgnoreCase))).Select(t => t.DisplayName);
        response.AddSuccessMessage(Format("supertext.review.ordered",
            placed[0].SupertextReviewService,
            string.Join(", ", languageNames),
            ReviewLogic.FormatPrice(placed.Sum(p => p.SupertextReviewPrice), placed[0].SupertextReviewCurrency),
            Date(pending.Quote.Due)));
    }

    /// <summary>The site's public address, for the webhook: <c>SUPERTEXT_SITE_URL</c>, else the address of this request.</summary>
    public string SiteUrl()
    {
        if (!string.IsNullOrWhiteSpace(store.SiteUrl))
        {
            return store.SiteUrl;
        }
        var request = http.HttpContext?.Request;
        return request is null ? null : $"{request.Scheme}://{request.Host}{request.PathBase}";
    }

    /// <summary>A review's status for the UI.</summary>
    public string Status(SupertextReviewInfo review) => review.SupertextReviewStatus switch
    {
        SupertextReviewInfo.StatusInProgress => localization.GetString("supertext.review.status.inprogress"),
        SupertextReviewInfo.StatusWritten => localization.GetString("supertext.review.status.written"),
        SupertextReviewInfo.StatusFailed => localization.GetString("supertext.review.status.failed"),
        _ => review.SupertextReviewStatus,
    };

    /// <summary>A date for the UI, in the server's time zone.</summary>
    public static string Date(DateTime value)
        => value <= DateTime.MinValue.AddDays(1) ? string.Empty
            : (value.Kind == DateTimeKind.Utc ? value.ToLocalTime() : value).ToString("g", CultureInfo.CurrentCulture);

    private void AddSkipped(IEnumerable<ReviewSkip> skipped, ICommandResponse response)
    {
        foreach (var skip in skipped)
        {
            var reason = Format(skip.Reason.Key, skip.Reason.Args);
            response.AddWarningMessage(string.IsNullOrEmpty(skip.Item) ? reason : skip.Item + ": " + reason);
        }
    }

    /// <summary>A UI text with its placeholders filled in.</summary>
    public string Format(string key, params object[] args)
        => args is null || args.Length == 0 ? localization.GetString(key) : string.Format(CultureInfo.CurrentCulture, localization.GetString(key), args);
}

/// <summary>
/// The <b>Supertext review</b> tab of content items and web pages: order a reviewed translation (AI translation checked
/// by a Supertext linguist) of the language version that is open. First click: price and delivery date; same click
/// again: order. Shows the item's reviews and <b>Update status</b>.
/// </summary>
public abstract class ReviewTabBase(
    IFormItemCollectionProvider formItemCollectionProvider,
    IFormDataBinder formDataBinder,
    IAuthenticatedUserAccessor userAccessor,
    ContentLanguages languages,
    SettingsStore store,
    ReviewService reviews,
    ReviewOrderFlow flow,
    ItemAccess access)
    : ModelEditPage<ReviewOrderModel>(formItemCollectionProvider, formDataBinder)
{
    private ReviewOrderModel model;

    protected override ReviewOrderModel Model => model ??= LoadModel().GetAwaiter().GetResult();

    /// <summary>The item and language the tab is open for.</summary>
    protected abstract Task<TabContext> GetContextAsync();

    public override async Task ConfigurePage()
    {
        PageConfiguration.Headline = LocalizationService.GetString("supertext.review.headline");
        PageConfiguration.SubmitConfiguration.Label = LocalizationService.GetString("supertext.review.submit");
        var callouts = new List<CalloutConfiguration> { Callout(LocalizationService.GetString("supertext.review.intro"), CalloutType.QuickTip) };
        if (string.IsNullOrEmpty(store.ApiKeyInEffect(store.Load())))
        {
            callouts.Add(Callout(flow.Format("supertext.error.missingapikey", SupertextApi.ApiKeyUrl, SupertextApi.SignupUrl), CalloutType.FriendlyWarning));
        }
        var context = await GetContextAsync();
        if (context is not null)
        {
            var itemReviews = await reviews.ForItemAsync(context.ContentItemId);
            if (itemReviews.Count > 0)
            {
                var all = await languages.AllAsync();
                var lines = itemReviews.Take(20).Select(r =>
                {
                    var language = all.FirstOrDefault(l => string.Equals(l.Language.Name, r.SupertextReviewTargetLanguage, StringComparison.OrdinalIgnoreCase))?.Language.DisplayName ?? r.SupertextReviewTargetLanguage;
                    var line = flow.Format("supertext.review.history.line", WebUtility.HtmlEncode(language), WebUtility.HtmlEncode(r.SupertextReviewService), WebUtility.HtmlEncode(flow.Status(r)),
                        ReviewOrderFlow.Date(r.SupertextReviewOrdered), ReviewOrderFlow.Date(r.SupertextReviewDue));
                    return string.IsNullOrEmpty(r.SupertextReviewError) ? line : line + " " + WebUtility.HtmlEncode(r.SupertextReviewError);
                });
                callouts.Add(Callout(LocalizationService.GetString("supertext.review.history.title") + "<br>" + string.Join("<br>", lines), CalloutType.FriendlyWarning));
                PageConfiguration.AdditionalActions.Add(new ButtonEditTemplateActionComponent(ActionType.Command)
                {
                    Identifier = "supertext-review-status",
                    Parameter = nameof(UpdateStatus),
                    Label = LocalizationService.GetString("supertext.review.updatestatus"),
                    ButtonColor = ButtonColor.Secondary,
                    SubmitFormData = false,
                });
            }
        }
        PageConfiguration.Callouts = callouts;
        await base.ConfigurePage();
    }

    protected override async Task<ICommandResponse> ProcessFormData(ReviewOrderModel formModel, ICollection<IFormItem> formItems)
    {
        var context = await GetContextAsync();
        var user = await userAccessor.Get();
        if (context is null || user is null || !await access.CanUpdateAsync(context, user.UserID))
        {
            return Failure(LocalizationService.GetString("supertext.translate.forbidden"));
        }
        var targets = (formModel.TargetLanguages ?? []).Where(t => !string.Equals(t, context.LanguageName, StringComparison.OrdinalIgnoreCase)).ToList();
        if (targets.Count == 0)
        {
            return Failure(LocalizationService.GetString("supertext.review.nolanguages"));
        }
        var response = ResponseFrom(new FormSubmissionResult(FormSubmissionStatus.ValidationSuccess));
        try
        {
            await flow.SubmitAsync(new ReviewQuoteRequest([new ReviewItem(context.ContentItemId, context.WebPage)], context.LanguageName, targets, formModel.Optimisation, formModel.Briefing, user.UserID), response);
        }
        catch (TranslationRequestException e)
        {
            return Failure(PlainText.FromHtml(flow.Format(e.UiMessage.Key, e.UiMessage.Args)));
        }
        return response;
    }

    /// <summary>Asks Supertext about this item's reviews on their way and writes delivered ones.</summary>
    [PageCommand(Permission = SystemPermissions.VIEW)]
    public async Task<ICommandResponse> UpdateStatus()
    {
        var context = await GetContextAsync();
        var response = new CommandResponse();
        if (context is null)
        {
            return response;
        }
        var open = (await reviews.ForItemAsync(context.ContentItemId)).Where(r => r.SupertextReviewStatus != SupertextReviewInfo.StatusWritten).ToList();
        foreach (var translationId in open.Select(r => r.SupertextReviewTranslationID).Distinct())
        {
            await reviews.CheckOrderAsync(translationId);
        }
        var after = await reviews.ForItemAsync(context.ContentItemId);
        response.AddInfoMessage(flow.Format("supertext.review.updated",
            after.Count(r => r.SupertextReviewStatus == SupertextReviewInfo.StatusWritten),
            after.Count(r => r.SupertextReviewStatus == SupertextReviewInfo.StatusInProgress),
            after.Count(r => r.SupertextReviewStatus == SupertextReviewInfo.StatusFailed)));
        return response;
    }

    private async Task<ReviewOrderModel> LoadModel()
    {
        var context = await GetContextAsync();
        if (context is null)
        {
            return new ReviewOrderModel();
        }
        var source = (await languages.AllAsync()).FirstOrDefault(l => string.Equals(l.Language.Name, context.LanguageName, StringComparison.OrdinalIgnoreCase));
        return new ReviewOrderModel { Source = source is null ? context.LanguageName : source.Language.DisplayName };
    }

    private ICommandResponse Failure(string message)
        => ResponseFrom(new FormSubmissionResult(FormSubmissionStatus.ValidationFailure)).AddErrorMessage(message);

    internal static CalloutConfiguration Callout(string html, CalloutType type)
        => new() { Content = html, ContentAsHtml = true, Type = type, Placement = CalloutPlacement.OnDesk };
}

/// <summary>Content hub → an item → <b>Supertext review</b>.</summary>
[UIEvaluatePermission(SystemPermissions.VIEW)]
public sealed class ContentItemReviewTab(
    IFormItemCollectionProvider formItemCollectionProvider,
    IFormDataBinder formDataBinder,
    IAuthenticatedUserAccessor userAccessor,
    ContentLanguages languages,
    SettingsStore store,
    ReviewService reviews,
    ReviewOrderFlow flow,
    ItemAccess access)
    : ReviewTabBase(formItemCollectionProvider, formDataBinder, userAccessor, languages, store, reviews, flow, access)
{
    [PageParameter(typeof(IntPageModelBinder), typeof(ContentItemEditSection))]
    public int ItemID { get; set; }

    [PageParameter(typeof(LanguageNameModelBinder), typeof(ContentHubContentLanguage))]
    public string LanguageName { get; set; }

    protected override Task<TabContext> GetContextAsync() => Task.FromResult(new TabContext(ItemID, LanguageName, null));
}

/// <summary>A website channel → a page → <b>Supertext review</b>.</summary>
[UIEvaluatePermission(SystemPermissions.UPDATE)]
public sealed class WebPageReviewTab(
    IFormItemCollectionProvider formItemCollectionProvider,
    IFormDataBinder formDataBinder,
    IAuthenticatedUserAccessor userAccessor,
    ContentLanguages languages,
    SettingsStore store,
    ReviewService reviews,
    ReviewOrderFlow flow,
    ItemAccess access)
    : ReviewTabBase(formItemCollectionProvider, formDataBinder, userAccessor, languages, store, reviews, flow, access)
{
    private readonly ItemAccess itemAccess = access;

    [PageParameter(typeof(WebPageUrlIdentifierPageModelBinder), typeof(WebPageLayout))]
    public WebPageUrlIdentifier WebPageIdentifier { get; set; }

    protected override Task<TabContext> GetContextAsync() => itemAccess.WebPageContextAsync(WebPageIdentifier);
}

/// <summary>
/// Configuration → Supertext Translation → <b>Reviewed translations</b>: every reviewed translation ordered from this
/// installation, with <b>Update status</b> and <b>Order for several items</b>.
/// </summary>
[UIEvaluatePermission(SystemPermissions.VIEW)]
public sealed class ReviewHistoryList(ReviewService reviews, ReviewOrderFlow flow, ContentLanguages languages) : ListingPage
{
    private const string StatusCaption = "supertext-status";
    private const string LanguageCaption = "supertext-language";

    protected override string ObjectType => SupertextReviewInfo.OBJECT_TYPE;

    public override async Task ConfigurePage()
    {
        PageConfiguration.ColumnConfigurations
            .AddColumn(nameof(SupertextReviewInfo.SupertextReviewItemName), LocalizationService.GetString("supertext.review.column.item"), searchable: true, sortable: true)
            .AddColumn(nameof(SupertextReviewInfo.SupertextReviewTargetLanguage), LanguageCaption)
            .AddColumn(nameof(SupertextReviewInfo.SupertextReviewService), LocalizationService.GetString("supertext.review.column.service"))
            .AddColumn(nameof(SupertextReviewInfo.SupertextReviewStatus), StatusCaption)
            .AddColumn(nameof(SupertextReviewInfo.SupertextReviewPrice), LocalizationService.GetString("supertext.review.column.price"))
            .AddColumn(nameof(SupertextReviewInfo.SupertextReviewCurrency), LocalizationService.GetString("supertext.review.column.currency"))
            .AddColumn(nameof(SupertextReviewInfo.SupertextReviewOrdered), LocalizationService.GetString("supertext.review.column.ordered"), defaultSortDirection: SortTypeEnum.Desc, sortable: true)
            .AddColumn(nameof(SupertextReviewInfo.SupertextReviewDue), LocalizationService.GetString("supertext.review.column.due"), sortable: true)
            .AddColumn(nameof(SupertextReviewInfo.SupertextReviewError), LocalizationService.GetString("supertext.review.column.note"));
        PageConfiguration.HeaderActions.AddLink<ReviewBulkOrder>(LocalizationService.GetString("supertext.review.bulk.page"), Icons.Plus);
        PageConfiguration.HeaderActions.AddCommand(LocalizationService.GetString("supertext.review.updatestatus"), nameof(UpdateAll), Icons.RotateRight);
        PageConfiguration.Callouts = [ReviewTabBase.Callout(LocalizationService.GetString("supertext.review.history.intro"), CalloutType.QuickTip)];
        await base.ConfigurePage();
    }

    protected override async Task<LoadDataResult> LoadData(AdminLoadDataSettings settings, CancellationToken cancellationToken)
    {
        var result = await base.LoadData(settings, cancellationToken);
        if (PageConfiguration.ColumnConfigurations is not List<ColumnConfiguration> columns)
        {
            return result;
        }
        var all = await languages.AllAsync(cancellationToken);
        var statusIndex = columns.FindIndex(c => c.Caption == StatusCaption);
        var languageIndex = columns.FindIndex(c => c.Caption == LanguageCaption);
        columns[statusIndex].Caption = LocalizationService.GetString("supertext.review.column.status");
        columns[languageIndex].Caption = LocalizationService.GetString("supertext.review.column.language");
        foreach (var row in result.Rows)
        {
            if (row.Cells is not List<Cell> cells)
            {
                continue;
            }
            if (cells[statusIndex] is StringCell status)
            {
                status.Value = flow.Status(new SupertextReviewInfo { SupertextReviewStatus = status.Value });
            }
            if (cells[languageIndex] is StringCell language)
            {
                language.Value = all.FirstOrDefault(l => string.Equals(l.Language.Name, language.Value, StringComparison.OrdinalIgnoreCase))?.Language.DisplayName ?? language.Value;
            }
        }
        return result;
    }

    /// <summary>Asks Supertext about every review on its way and writes delivered ones.</summary>
    [PageCommand(Permission = SystemPermissions.VIEW)]
    public async Task<ICommandResponse> UpdateAll()
    {
        var orders = await reviews.CheckOpenAsync();
        return ResponseFrom(new RowActionResult(reload: true)).AddInfoMessage(flow.Format("supertext.review.updatedall", orders));
    }
}

/// <summary>
/// Configuration → Supertext Translation → Reviewed translations → <b>Order for several items</b>: one Supertext order
/// per language with the texts of every chosen Content hub item (at most 50).
/// </summary>
[UIEvaluatePermission(SystemPermissions.VIEW)]
public sealed class ReviewBulkOrder(
    IFormItemCollectionProvider formItemCollectionProvider,
    IFormDataBinder formDataBinder,
    IAuthenticatedUserAccessor userAccessor,
    ContentLanguages languages,
    SettingsStore store,
    ReviewOrderFlow flow,
    ItemAccess access,
    IInfoProvider<ContentItemInfo> contentItems)
    : ModelEditPage<ReviewBulkModel>(formItemCollectionProvider, formDataBinder)
{
    private ReviewBulkModel model;

    protected override ReviewBulkModel Model => model ??= new ReviewBulkModel
    {
        SourceLanguage = languages.AllAsync().GetAwaiter().GetResult().FirstOrDefault(l => l.IsDefault)?.Language.Name,
    };

    public override async Task ConfigurePage()
    {
        PageConfiguration.Headline = LocalizationService.GetString("supertext.review.bulk.page");
        PageConfiguration.SubmitConfiguration.Label = LocalizationService.GetString("supertext.review.submit");
        var callouts = new List<CalloutConfiguration> { ReviewTabBase.Callout(LocalizationService.GetString("supertext.review.intro"), CalloutType.QuickTip) };
        if (string.IsNullOrEmpty(store.ApiKeyInEffect(store.Load())))
        {
            callouts.Add(ReviewTabBase.Callout(flow.Format("supertext.error.missingapikey", SupertextApi.ApiKeyUrl, SupertextApi.SignupUrl), CalloutType.FriendlyWarning));
        }
        PageConfiguration.Callouts = callouts;
        await base.ConfigurePage();
    }

    protected override async Task<ICommandResponse> ProcessFormData(ReviewBulkModel formModel, ICollection<IFormItem> formItems)
    {
        var user = await userAccessor.Get();
        if (user is null)
        {
            return Failure(LocalizationService.GetString("supertext.translate.forbidden"));
        }
        var guids = (formModel.Items ?? []).Select(i => i.Identifier).Distinct().ToList();
        var ids = guids.Count == 0 ? [] : (await ContentItemIdsAsync(guids));
        var items = new List<ReviewItem>();
        foreach (var id in ids)
        {
            if (await access.CanUpdateAsync(new TabContext(id, formModel.SourceLanguage, null), user.UserID))
            {
                items.Add(new ReviewItem(id));
            }
        }
        if (items.Count == 0)
        {
            return Failure(LocalizationService.GetString("supertext.review.noitems"));
        }
        var targets = (formModel.TargetLanguages ?? []).Where(t => !string.Equals(t, formModel.SourceLanguage, StringComparison.OrdinalIgnoreCase)).ToList();
        if (targets.Count == 0)
        {
            return Failure(LocalizationService.GetString("supertext.review.nolanguages"));
        }
        var response = ResponseFrom(new FormSubmissionResult(FormSubmissionStatus.ValidationSuccess));
        try
        {
            await flow.SubmitAsync(new ReviewQuoteRequest(items, formModel.SourceLanguage, targets, formModel.Optimisation, formModel.Briefing, user.UserID), response);
        }
        catch (TranslationRequestException e)
        {
            return Failure(PlainText.FromHtml(flow.Format(e.UiMessage.Key, e.UiMessage.Args)));
        }
        return response;
    }

    private async Task<List<int>> ContentItemIdsAsync(IReadOnlyCollection<Guid> guids)
        => (await contentItems.Get()
                .WhereIn(nameof(ContentItemInfo.ContentItemGUID), guids)
                .Column(nameof(ContentItemInfo.ContentItemID))
                .GetEnumerableTypedResultAsync())
            .Select(i => i.ContentItemID)
            .ToList();

    private ICommandResponse Failure(string message)
        => ResponseFrom(new FormSubmissionResult(FormSubmissionStatus.ValidationFailure)).AddErrorMessage(message);
}
