using System.Globalization;
using CMS.ContentEngine;
using CMS.ContentEngine.Internal;
using CMS.DataEngine;
using CMS.Membership;
using CMS.Websites;
using CMS.Websites.Internal;
using Kentico.Xperience.Admin.Base;
using Kentico.Xperience.Admin.Base.Authentication;
using Kentico.Xperience.Admin.Base.FormAnnotations;
using Kentico.Xperience.Admin.Base.Forms;
using Kentico.Xperience.Admin.Base.Forms.Internal;
using Kentico.Xperience.Admin.Base.UIPages;
using Kentico.Xperience.Admin.Websites;
using Kentico.Xperience.Admin.Websites.UIPages;
using Supertext.Kentico.Xperience.Translation.Admin;
using Supertext.Kentico.Xperience.Translation.Core;
using Supertext.Kentico.Xperience.Translation.Services;

[assembly: UIPage(
    parentType: typeof(ContentItemEditSection),
    slug: "supertext",
    uiPageType: typeof(ContentItemSupertextTab),
    name: "{$supertext.tab.name$}",
    templateName: TemplateNames.EDIT,
    order: 250)]

[assembly: UIPage(
    parentType: typeof(WebPageLayout),
    slug: "supertext",
    uiPageType: typeof(WebPageSupertextTab),
    name: "{$supertext.tab.name$}",
    templateName: TemplateNames.EDIT,
    order: 450,
    Icon = Icons.Translate)]

namespace Supertext.Kentico.Xperience.Translation.Admin;

/// <summary>The <b>Supertext</b> tab's form.</summary>
public sealed class TranslateModel
{
    [TextWithLabelComponent(Label = "{$supertext.translate.source.label$}", Order = 1)]
    public string Source { get; set; }

    [GeneralSelectorComponent(typeof(TargetLanguagesProvider), Label = "{$supertext.translate.targets.label$}", ExplanationText = "{$supertext.translate.targets.explanation$}", Order = 2)]
    public IEnumerable<string> TargetLanguages { get; set; } = [];

    [CheckBoxComponent(Label = "{$supertext.translate.overwrite.label$}", ExplanationText = "{$supertext.translate.overwrite.explanation$}", Order = 3)]
    public bool Overwrite { get; set; }
}

/// <summary>Which item and language version the tab is open for.</summary>
public sealed record TabContext(int ContentItemId, string LanguageName, WebPageRef WebPage);

/// <summary>
/// The <b>Supertext</b> tab of content items and web pages: translate the language version that is open into
/// other languages. Each language gets a draft (new language version, or with <b>Overwrite</b> a new draft of the
/// existing one); nothing is published.
/// </summary>
public abstract class TranslateTabBase(
    IFormItemCollectionProvider formItemCollectionProvider,
    IFormDataBinder formDataBinder,
    IAuthenticatedUserAccessor userAccessor,
    ContentLanguages languages,
    SettingsStore store,
    ContentTranslator translator,
    IInfoProvider<ContentItemLanguageMetadataInfo> languageMetadataProvider)
    : ModelEditPage<TranslateModel>(formItemCollectionProvider, formDataBinder)
{
    private TranslateModel model;

    protected override TranslateModel Model => model ??= LoadModel().GetAwaiter().GetResult();

    /// <summary>The item and language the tab is open for.</summary>
    protected abstract Task<TabContext> GetContextAsync();

    /// <summary>Whether the user may change this item (checked again when translating).</summary>
    protected abstract Task<bool> CanUpdateAsync(TabContext context, int userId);

    public override async Task ConfigurePage()
    {
        PageConfiguration.Headline = LocalizationService.GetString("supertext.translate.headline");
        PageConfiguration.SubmitConfiguration.Label = LocalizationService.GetString("supertext.translate.submit");
        var callouts = new List<CalloutConfiguration>
        {
            Callout(LocalizationService.GetString("supertext.translate.intro"), CalloutType.QuickTip),
        };
        if (string.IsNullOrEmpty(store.ApiKeyInEffect(store.Load())))
        {
            callouts.Add(Callout(Format(new Message("supertext.error.missingapikey", SupertextApi.ApiKeyUrl, SupertextApi.SignupUrl)), CalloutType.FriendlyWarning));
        }
        PageConfiguration.Callouts = callouts;
        await base.ConfigurePage();
    }

    protected override async Task<ICommandResponse> ProcessFormData(TranslateModel formModel, ICollection<IFormItem> formItems)
    {
        var context = await GetContextAsync();
        var user = await userAccessor.Get();
        if (context is null || user is null || !await CanUpdateAsync(context, user.UserID))
        {
            return Failure(LocalizationService.GetString("supertext.translate.forbidden"));
        }
        var targets = (formModel.TargetLanguages ?? []).Where(t => !string.Equals(t, context.LanguageName, StringComparison.OrdinalIgnoreCase)).ToList();
        if (targets.Count == 0)
        {
            return Failure(LocalizationService.GetString("supertext.translate.nolanguages"));
        }

        IReadOnlyList<LanguageResult> results;
        try
        {
            results = await translator.TranslateAsync(new TranslationRequest(context.ContentItemId, context.LanguageName, targets, formModel.Overwrite, user.UserID, context.WebPage));
        }
        catch (TranslationRequestException e)
        {
            return Failure(PlainText.FromHtml(Format(e.UiMessage)));
        }

        var response = ResponseFrom(new FormSubmissionResult(FormSubmissionStatus.ValidationSuccess));
        foreach (var result in results)
        {
            switch (result.Outcome)
            {
                case TranslationOutcome.Created:
                    response.AddSuccessMessage(Format(new Message("supertext.translate.created", result.Language, result.Texts)));
                    break;
                case TranslationOutcome.Updated:
                    response.AddSuccessMessage(Format(new Message("supertext.translate.updated", result.Language, result.Texts)));
                    break;
                case TranslationOutcome.Skipped:
                    response.AddWarningMessage(Format(new Message("supertext.translate.skipped", result.Language)));
                    break;
                case TranslationOutcome.Failed:
                    response.AddErrorMessage(Format(new Message("supertext.translate.failed", result.Language, PlainText.FromHtml(Format(result.Message)))));
                    break;
                default:
                    response.AddErrorMessage(Format(new Message("supertext.translate.notsaved", result.Language)));
                    break;
            }
            if (result.Shortened > 0)
            {
                response.AddWarningMessage(Format(new Message("supertext.translate.shortened", result.Language, result.Shortened)));
            }
        }
        model = null;
        return response;
    }

    private async Task<TranslateModel> LoadModel()
    {
        var context = await GetContextAsync();
        if (context is null)
        {
            return new TranslateModel();
        }
        var all = await languages.AllAsync();
        var source = all.FirstOrDefault(l => string.Equals(l.Language.Name, context.LanguageName, StringComparison.OrdinalIgnoreCase));
        var existing = (await languageMetadataProvider.Get()
                .WhereEquals(nameof(ContentItemLanguageMetadataInfo.ContentItemLanguageMetadataContentItemID), context.ContentItemId)
                .Column(nameof(ContentItemLanguageMetadataInfo.ContentItemLanguageMetadataContentLanguageID))
                .GetEnumerableTypedResultAsync())
            .Select(m => m.ContentItemLanguageMetadataContentLanguageID)
            .ToHashSet();
        return new TranslateModel
        {
            Source = source is null ? context.LanguageName : source.Language.DisplayName,
            // Preselected: the languages the item doesn't exist in yet.
            TargetLanguages = all.Where(l => l.Id != source?.Id && !existing.Contains(l.Id)).Select(l => l.Language.Name).ToList(),
        };
    }

    private ICommandResponse Failure(string message)
        => ResponseFrom(new FormSubmissionResult(FormSubmissionStatus.ValidationFailure)).AddErrorMessage(message);

    private static CalloutConfiguration Callout(string html, CalloutType type)
        => new() { Content = html, ContentAsHtml = true, Type = type, Placement = CalloutPlacement.OnDesk };

    protected string Format(Message message)
        => message is null ? string.Empty
            : message.Args.Length == 0 ? LocalizationService.GetString(message.Key)
            : string.Format(CultureInfo.CurrentCulture, LocalizationService.GetString(message.Key), message.Args);
}

/// <summary>Content hub → an item → <b>Supertext</b>.</summary>
[UIEvaluatePermission(SystemPermissions.VIEW)]
public sealed class ContentItemSupertextTab(
    IFormItemCollectionProvider formItemCollectionProvider,
    IFormDataBinder formDataBinder,
    IAuthenticatedUserAccessor userAccessor,
    ContentLanguages languages,
    SettingsStore store,
    ContentTranslator translator,
    IInfoProvider<ContentItemLanguageMetadataInfo> languageMetadataProvider,
    ItemAccess access)
    : TranslateTabBase(formItemCollectionProvider, formDataBinder, userAccessor, languages, store, translator, languageMetadataProvider)
{
    [PageParameter(typeof(IntPageModelBinder), typeof(ContentItemEditSection))]
    public int ItemID { get; set; }

    [PageParameter(typeof(LanguageNameModelBinder), typeof(ContentHubContentLanguage))]
    public string LanguageName { get; set; }

    protected override Task<TabContext> GetContextAsync() => Task.FromResult(new TabContext(ItemID, LanguageName, null));

    protected override Task<bool> CanUpdateAsync(TabContext context, int userId) => access.CanUpdateAsync(context, userId);
}

/// <summary>A website channel → a page → <b>Supertext</b>.</summary>
[UIEvaluatePermission(SystemPermissions.UPDATE)]
public sealed class WebPageSupertextTab(
    IFormItemCollectionProvider formItemCollectionProvider,
    IFormDataBinder formDataBinder,
    IAuthenticatedUserAccessor userAccessor,
    ContentLanguages languages,
    SettingsStore store,
    ContentTranslator translator,
    IInfoProvider<ContentItemLanguageMetadataInfo> languageMetadataProvider,
    ItemAccess access)
    : TranslateTabBase(formItemCollectionProvider, formDataBinder, userAccessor, languages, store, translator, languageMetadataProvider)
{
    [PageParameter(typeof(WebPageUrlIdentifierPageModelBinder), typeof(WebPageLayout))]
    public WebPageUrlIdentifier WebPageIdentifier { get; set; }

    protected override Task<TabContext> GetContextAsync() => access.WebPageContextAsync(WebPageIdentifier);

    protected override Task<bool> CanUpdateAsync(TabContext context, int userId) => access.CanUpdateAsync(context, userId);
}

/// <summary>Which item a Supertext tab is open for, and whether the user may change it (shared by the AI and the review tab).</summary>
public sealed class ItemAccess(
    IInfoProvider<ContentItemInfo> contentItemProvider,
    IWorkspacePermissionEvaluator workspacePermissionEvaluator,
    IInfoProvider<WebPageItemInfo> webPageItemProvider,
    IInfoProvider<UserInfo> userProvider,
    IInfoProvider<UserRoleInfo> userRoleProvider,
    IWebPageAclRolePermissionEvaluator aclEvaluator)
{
    /// <summary>The page a web page tab is open for.</summary>
    public async Task<TabContext> WebPageContextAsync(WebPageUrlIdentifier identifier)
    {
        var page = await webPageItemProvider.GetAsync(identifier.WebPageItemID);
        return page is null
            ? null
            : new TabContext(page.WebPageItemContentItemID, identifier.LanguageName, new WebPageRef(page.WebPageItemID, page.WebPageItemWebsiteChannelID));
    }

    /// <summary>
    /// Content hub: <i>Update</i> in the item's workspace. Web pages: an administrator, or a role with <i>Update</i> on
    /// the page (page-level permissions).
    /// </summary>
    public async Task<bool> CanUpdateAsync(TabContext context, int userId)
    {
        if (context.WebPage is null)
        {
            var item = await contentItemProvider.GetAsync(context.ContentItemId);
            return item is not null
                && (await workspacePermissionEvaluator.Evaluate(SystemPermissions.UPDATE, typeof(ContentHubApplication), item.ContentItemWorkspaceID)).Succeeded;
        }
        var user = (await userProvider.Get().WhereEquals(nameof(UserInfo.UserID), userId).TopN(1).GetEnumerableTypedResultAsync()).FirstOrDefault();
        if (user is null)
        {
            return false;
        }
        if (user.IsAdministrator())
        {
            return true;
        }
        var roleIds = (await userRoleProvider.Get()
                .WhereEquals(nameof(UserRoleInfo.UserID), userId)
                .Column(nameof(UserRoleInfo.RoleID))
                .GetEnumerableTypedResultAsync())
            .Select(r => r.RoleID);
        foreach (var roleId in roleIds)
        {
            if (await aclEvaluator.HasRolePermission(context.WebPage.WebPageItemId, context.WebPage.WebsiteChannelId, roleId, WebPageAclPermissions.UPDATE))
            {
                return true;
            }
        }
        return false;
    }
}
