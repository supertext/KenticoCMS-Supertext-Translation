using CMS.ContentEngine;
using CMS.Membership;
using Kentico.Xperience.Admin.Base;
using Kentico.Xperience.Admin.Base.FormAnnotations;
using Kentico.Xperience.Admin.Base.Forms;
using Kentico.Xperience.Admin.Base.Forms.Internal;
using Supertext.Kentico.Xperience.Translation.Admin;
using Supertext.Kentico.Xperience.Translation.Core;
using Supertext.Kentico.Xperience.Translation.Services;

[assembly: UIPage(
    parentType: typeof(SupertextApplication),
    slug: "languages",
    uiPageType: typeof(LanguageMappingList),
    name: "{$supertext.languages.page$}",
    templateName: TemplateNames.LISTING,
    order: 200)]

[assembly: UIPage(
    parentType: typeof(LanguageMappingList),
    slug: PageParameterConstants.PARAMETERIZED_SLUG,
    uiPageType: typeof(LanguageMappingEdit),
    name: "{$supertext.languages.edit$}",
    templateName: TemplateNames.EDIT,
    order: UIPageOrder.NoOrder)]

namespace Supertext.Kentico.Xperience.Translation.Admin;

/// <summary>
/// Configuration → Supertext Translation → <b>Language mapping</b>: every content language with the Supertext
/// language it is translated into (the stored choice, else the suggestion: the exact match or the SDK's default).
/// A language without one is marked "Please choose" and can't be translated until it is mapped.
/// </summary>
[UIEvaluatePermission(SystemPermissions.VIEW)]
public sealed class LanguageMappingList(SettingsStore store, ContentLanguages languages) : ListingPage
{
    private const string TargetCaption = "supertext-target";

    protected override string ObjectType => ContentLanguageInfo.OBJECT_TYPE;

    public override async Task ConfigurePage()
    {
        PageConfiguration.ColumnConfigurations
            .AddColumn(nameof(ContentLanguageInfo.ContentLanguageDisplayName), LocalizationService.GetString("supertext.languages.column.language"), defaultSortDirection: SortTypeEnum.Asc, sortable: true, searchable: true)
            .AddColumn(nameof(ContentLanguageInfo.ContentLanguageName), LocalizationService.GetString("supertext.languages.column.name"), searchable: true)
            .AddColumn(nameof(ContentLanguageInfo.ContentLanguageCultureFormat), LocalizationService.GetString("supertext.languages.column.culture"))
            .AddColumn(nameof(ContentLanguageInfo.ContentLanguageID), TargetCaption);
        PageConfiguration.AddEditRowAction<LanguageMappingEdit>();
        PageConfiguration.Callouts =
        [
            new CalloutConfiguration
            {
                Content = LocalizationService.GetString("supertext.languages.explanation"),
                ContentAsHtml = true,
                Type = CalloutType.QuickTip,
                Placement = CalloutPlacement.OnDesk,
            },
        ];
        await base.ConfigurePage();
    }

    protected override async Task<LoadDataResult> LoadData(LoadDataSettings settings, CancellationToken cancellationToken)
    {
        var result = await base.LoadData(settings, cancellationToken);
        var mapping = store.Load().LanguageMapping;
        var all = await languages.AllAsync(cancellationToken);
        if (PageConfiguration.ColumnConfigurations is not List<ColumnConfiguration> columns)
        {
            return result;
        }
        var targetIndex = columns.FindIndex(c => c.Caption == TargetCaption);
        columns[targetIndex].Caption = LocalizationService.GetString("supertext.languages.column.target");
        foreach (var row in result.Rows)
        {
            if (row.Cells is not List<Cell> cells || targetIndex < 0 || cells[targetIndex] is not StringCell cell)
            {
                continue;
            }
            var entry = all.FirstOrDefault(l => l.Id.ToString(System.Globalization.CultureInfo.InvariantCulture) == cell.Value);
            cell.Value = entry is null ? string.Empty : Describe(entry.Language, mapping);
        }
        return result;
    }

    private string Describe(ContentLanguage language, IReadOnlyDictionary<string, string> mapping)
    {
        var target = LanguageMapping.TargetOrNull(language, mapping);
        if (target is null)
        {
            return LocalizationService.GetString("supertext.languages.choose");
        }
        var name = LanguageMapping.TargetOptions.FirstOrDefault(t => t.Code == target)?.Name;
        return name is null ? target : $"{name} ({target})";
    }
}

/// <summary>The mapping form of one language.</summary>
public sealed class LanguageMappingModel
{
    [TextWithLabelComponent(Label = "{$supertext.languages.column.language$}", Order = 1)]
    public string Language { get; set; }

    [DropDownComponent(Label = "{$supertext.languages.target.label$}", ExplanationText = "{$supertext.languages.target.explanation$}", DataProviderType = typeof(SupertextTargetOptionsProvider), Order = 2)]
    public string Target { get; set; }

    [TextWithLabelComponent(Label = "{$supertext.languages.inuse.label$}", Order = 3)]
    public string InUse { get; set; }
}

/// <summary>Maps one content language to a Supertext language (empty = use the suggestion).</summary>
[UIEvaluatePermission(SystemPermissions.UPDATE)]
public sealed class LanguageMappingEdit(
    IFormItemCollectionProvider formItemCollectionProvider,
    IFormDataBinder formDataBinder,
    SettingsStore store,
    ContentLanguages languages)
    : ModelEditPage<LanguageMappingModel>(formItemCollectionProvider, formDataBinder)
{
    private LanguageMappingModel model;

    [PageParameter(typeof(IntPageModelBinder))]
    public int LanguageId { get; set; }

    protected override LanguageMappingModel Model => model ??= Load();

    protected override async Task<ICommandResponse> ProcessFormData(LanguageMappingModel formModel, ICollection<IFormItem> formItems)
    {
        var entry = await languages.ByIdAsync(LanguageId);
        if (entry is null)
        {
            return ResponseFrom(new FormSubmissionResult(FormSubmissionStatus.ValidationFailure))
                .AddErrorMessage(LocalizationService.GetString("supertext.translate.notfound"));
        }
        await store.UpdateAsync(settings =>
        {
            if (string.IsNullOrWhiteSpace(formModel.Target))
            {
                settings.LanguageMapping.Remove(entry.Language.Name);
            }
            else
            {
                settings.LanguageMapping[entry.Language.Name] = formModel.Target.Trim();
            }
        });
        model = null;
        return ResponseFrom(new FormSubmissionResult(FormSubmissionStatus.ValidationSuccess))
            .AddSuccessMessage(LocalizationService.GetString("supertext.languages.saved"));
    }

    private LanguageMappingModel Load()
    {
        var entry = languages.ByIdAsync(LanguageId).GetAwaiter().GetResult();
        if (entry is null)
        {
            return new LanguageMappingModel();
        }
        var mapping = store.Load().LanguageMapping;
        mapping.TryGetValue(entry.Language.Name, out var stored);
        var inEffect = LanguageMapping.TargetOrNull(entry.Language, mapping);
        return new LanguageMappingModel
        {
            Language = $"{entry.Language.DisplayName} ({entry.Language.Code})",
            Target = stored ?? string.Empty,
            InUse = inEffect is null
                ? LocalizationService.GetString("supertext.languages.choose")
                : $"{LanguageMapping.TargetOptions.FirstOrDefault(t => t.Code == inEffect)?.Name ?? inEffect} ({inEffect})",
        };
    }
}
