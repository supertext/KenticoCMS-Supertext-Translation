using System.Globalization;
using CMS.Membership;
using Kentico.Xperience.Admin.Base;
using Kentico.Xperience.Admin.Base.FormAnnotations;
using Kentico.Xperience.Admin.Base.Forms;
using Kentico.Xperience.Admin.Base.Forms.Internal;
using Kentico.Xperience.Admin.Base.UIPages;
using Supertext.Kentico.Xperience.Translation.Admin;
using Supertext.Kentico.Xperience.Translation.Core;
using Supertext.Kentico.Xperience.Translation.Services;

[assembly: UIPage(
    parentType: typeof(TaxonomyEditSection),
    slug: "supertext",
    uiPageType: typeof(TaxonomySupertextPage),
    name: "{$supertext.tab.name$}",
    templateName: TemplateNames.EDIT,
    order: 2147483000)]

namespace Supertext.Kentico.Xperience.Translation.Admin;

/// <summary>The form of a taxonomy's <b>Supertext</b> page.</summary>
public sealed class TaxonomyTranslateModel
{
    [TextWithLabelComponent(Label = "{$supertext.translate.source.label$}", Order = 1)]
    public string Source { get; set; }

    [GeneralSelectorComponent(typeof(NonDefaultLanguagesProvider), Label = "{$supertext.translate.targets.label$}", ExplanationText = "{$supertext.taxonomy.targets.explanation$}", Order = 2)]
    public IEnumerable<string> TargetLanguages { get; set; } = [];

    [CheckBoxComponent(Label = "{$supertext.taxonomy.overwrite.label$}", ExplanationText = "{$supertext.taxonomy.overwrite.explanation$}", Order = 3)]
    public bool Overwrite { get; set; }
}

/// <summary>
/// Configuration → Taxonomies → a taxonomy → <b>Supertext</b>: translates the taxonomy's name and its tags' titles
/// and descriptions from the default language into the chosen languages (saved at once; tags have no drafts).
/// </summary>
[UIEvaluatePermission(SystemPermissions.UPDATE)]
public sealed class TaxonomySupertextPage(
    IFormItemCollectionProvider formItemCollectionProvider,
    IFormDataBinder formDataBinder,
    ContentLanguages languages,
    SettingsStore store,
    TaxonomyTranslator translator)
    : ModelEditPage<TaxonomyTranslateModel>(formItemCollectionProvider, formDataBinder)
{
    private TaxonomyTranslateModel model;

    [PageParameter(typeof(IntPageModelBinder), typeof(TaxonomyEditSection))]
    public int TaxonomyID { get; set; }

    protected override TaxonomyTranslateModel Model => model ??= LoadModel().GetAwaiter().GetResult();

    public override async Task ConfigurePage()
    {
        PageConfiguration.Headline = LocalizationService.GetString("supertext.taxonomy.headline");
        PageConfiguration.SubmitConfiguration.Label = LocalizationService.GetString("supertext.translate.submit");
        var callouts = new List<CalloutConfiguration>
        {
            Callout(LocalizationService.GetString("supertext.taxonomy.intro"), CalloutType.QuickTip),
        };
        if (string.IsNullOrEmpty(store.ApiKeyInEffect(store.Load())))
        {
            callouts.Add(Callout(Format(new Message("supertext.error.missingapikey", SupertextApi.ApiKeyUrl, SupertextApi.SignupUrl)), CalloutType.FriendlyWarning));
        }
        PageConfiguration.Callouts = callouts;
        await base.ConfigurePage();
    }

    protected override async Task<ICommandResponse> ProcessFormData(TaxonomyTranslateModel formModel, ICollection<IFormItem> formItems)
    {
        var all = await languages.AllAsync();
        var targets = (formModel.TargetLanguages ?? [])
            .Where(t => all.Any(l => !l.IsDefault && string.Equals(l.Language.Name, t, StringComparison.OrdinalIgnoreCase)))
            .ToList();
        if (targets.Count == 0)
        {
            return Failure(LocalizationService.GetString("supertext.taxonomy.nolanguages"));
        }

        IReadOnlyList<TaxonomyLanguageResult> results;
        try
        {
            results = await translator.TranslateAsync(TaxonomyID, targets, formModel.Overwrite);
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
                case TaxonomyOutcome.Translated:
                    response.AddSuccessMessage(Format(new Message("supertext.taxonomy.translated", result.Language, result.Texts)));
                    break;
                case TaxonomyOutcome.UpToDate:
                    response.AddWarningMessage(Format(new Message("supertext.taxonomy.uptodate", result.Language)));
                    break;
                case TaxonomyOutcome.Failed:
                    response.AddErrorMessage(Format(new Message("supertext.translate.failed", result.Language, PlainText.FromHtml(Format(result.Message)))));
                    break;
                default:
                    response.AddErrorMessage(Format(new Message("supertext.taxonomy.notsaved", result.Language)));
                    break;
            }
            if (result.Shortened > 0)
            {
                response.AddWarningMessage(Format(new Message("supertext.taxonomy.shortened", result.Language, result.Shortened)));
            }
        }
        model = null;
        return response;
    }

    private async Task<TaxonomyTranslateModel> LoadModel()
    {
        var all = await languages.AllAsync();
        var source = all.FirstOrDefault(l => l.IsDefault);
        return new TaxonomyTranslateModel
        {
            Source = source?.Language.DisplayName ?? string.Empty,
            // Preselected: the languages in which a tag (or the taxonomy) still has no title.
            TargetLanguages = await translator.LanguagesMissingTitlesAsync(TaxonomyID),
        };
    }

    private ICommandResponse Failure(string message)
        => ResponseFrom(new FormSubmissionResult(FormSubmissionStatus.ValidationFailure)).AddErrorMessage(message);

    private static CalloutConfiguration Callout(string html, CalloutType type)
        => new() { Content = html, ContentAsHtml = true, Type = type, Placement = CalloutPlacement.OnDesk };

    private string Format(Message message)
        => message is null ? string.Empty
            : message.Args.Length == 0 ? LocalizationService.GetString(message.Key)
            : string.Format(CultureInfo.CurrentCulture, LocalizationService.GetString(message.Key), message.Args);
}
