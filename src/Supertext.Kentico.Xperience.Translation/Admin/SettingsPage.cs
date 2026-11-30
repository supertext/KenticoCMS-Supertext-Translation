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
    slug: "settings",
    uiPageType: typeof(SettingsPage),
    name: "{$supertext.settings.page$}",
    templateName: TemplateNames.EDIT,
    order: 100)]

namespace Supertext.Kentico.Xperience.Translation.Admin;

/// <summary>The settings form.</summary>
public sealed class SettingsModel
{
    [PasswordComponent(Label = "{$supertext.settings.apikey.label$}", ExplanationText = "{$supertext.settings.apikey.explanation$}", ExplanationTextAsHtml = true, IgnorePasswordPolicy = true, Order = 1)]
    public string ApiKey { get; set; }

    [DropDownComponent(Label = "{$supertext.settings.politeness.label$}", ExplanationText = "{$supertext.settings.politeness.explanation$}", DataProviderType = typeof(PolitenessOptionsProvider), Order = 2)]
    public string Politeness { get; set; } = "default";

    [CheckBoxComponent(Label = "{$supertext.settings.reports.label$}", ExplanationText = "{$supertext.settings.reports.explanation$}", Order = 3)]
    public bool SendVersionInformation { get; set; } = true;

    [TextWithLabelComponent(Label = "{$supertext.settings.version.label$}", Order = 4)]
    public string Version { get; set; }
}

/// <summary>
/// Configuration → Supertext Translation → <b>Settings</b>: the API key (encrypted; an environment key wins), the
/// form of address and version reports, with the API key status, <b>Check API key</b> and <b>Send configuration
/// to Supertext</b>. Saving checks the key and sends a version report (Supertext Plugin Health).
/// </summary>
[UIEvaluatePermission(SystemPermissions.VIEW)]
public sealed class SettingsPage(
    IFormItemCollectionProvider formItemCollectionProvider,
    IFormDataBinder formDataBinder,
    SettingsStore store,
    SupertextReporting reporting)
    : ModelEditPage<SettingsModel>(formItemCollectionProvider, formDataBinder)
{
    private SettingsModel model;

    protected override SettingsModel Model => model ??= Load();

    public override async Task ConfigurePage()
    {
        PageConfiguration.Headline = LocalizationService.GetString("supertext.settings.page");
        PageConfiguration.SubmitConfiguration.Label = LocalizationService.GetString("supertext.settings.save");
        PageConfiguration.Callouts = Callouts();
        PageConfiguration.AdditionalActions.Add(new ButtonEditTemplateActionComponent(ActionType.Command)
        {
            Identifier = "supertext-check-key",
            Parameter = nameof(CheckApiKey),
            Label = LocalizationService.GetString("supertext.settings.checkkey"),
            ButtonColor = ButtonColor.Secondary,
            Icon = Icons.Key,
            SubmitFormData = false,
        });
        PageConfiguration.AdditionalActions.Add(new ButtonEditTemplateActionComponent(ActionType.Command)
        {
            Identifier = "supertext-send-configuration",
            Parameter = nameof(SendConfiguration),
            Label = LocalizationService.GetString("supertext.settings.sendconfig"),
            ButtonColor = ButtonColor.Secondary,
            SubmitFormData = false,
        });
        await base.ConfigurePage();
    }

    protected override async Task<ICommandResponse> ProcessFormData(SettingsModel formModel, ICollection<IFormItem> formItems)
    {
        if (!await CanUpdate())
        {
            return ResponseFrom(new FormSubmissionResult(FormSubmissionStatus.ValidationFailure))
                .AddErrorMessage(LocalizationService.GetString("supertext.settings.forbidden"));
        }
        await store.UpdateAsync(settings =>
        {
            if (!string.IsNullOrWhiteSpace(formModel.ApiKey))
            {
                settings.ProtectedApiKey = store.Protect(formModel.ApiKey);
            }
            settings.Politeness = formModel.Politeness is "more" or "less" ? formModel.Politeness : "default";
            settings.SendVersionInformation = formModel.SendVersionInformation;
        });
        var result = await reporting.AfterSettingsSavedAsync();
        var response = ResponseFrom(new FormSubmissionResult(FormSubmissionStatus.ValidationSuccess))
            .AddSuccessMessage(LocalizationService.GetString("supertext.settings.saved"));
        if (result?.Check is not null)
        {
            AddKeyCheckMessage(response, result.Check);
        }
        model = null;
        return response;
    }

    /// <summary><b>Check API key</b>: the key in effect against Supertext (cost-free <c>GET account</c>), result stored and shown.</summary>
    [PageCommand(Permission = SystemPermissions.UPDATE)]
    public async Task<ICommandResponse> CheckApiKey()
    {
        var result = await reporting.AfterSettingsSavedAsync();
        var response = new CommandResponse();
        if (result?.Check is null)
        {
            return response.AddErrorMessage(LocalizationService.GetString("supertext.keycheck.none"));
        }
        AddKeyCheckMessage(response, result.Check);
        return response;
    }

    /// <summary><b>Send configuration to Supertext</b>: the installed integration packages and the language mapping, now.</summary>
    [PageCommand(Permission = SystemPermissions.UPDATE)]
    public async Task<ICommandResponse> SendConfiguration()
    {
        var response = new CommandResponse();
        if (!SupertextReporting.Enabled(store.Load()))
        {
            return response.AddWarningMessage(LocalizationService.GetString("supertext.settings.sendconfig.off"));
        }
        var result = await reporting.SendConfigurationAsync();
        return result?.Sent == true
            ? response.AddSuccessMessage(LocalizationService.GetString("supertext.settings.sendconfig.sent"))
            : response.AddErrorMessage(LocalizationService.GetString("supertext.settings.sendconfig.failed"));
    }

    private SettingsModel Load()
    {
        var settings = store.Load();
        var version = PackageVersion.Current;
        return new SettingsModel
        {
            Politeness = settings.PolitenessOrDefault,
            SendVersionInformation = settings.SendVersionInformation,
            Version = string.IsNullOrEmpty(version) ? "?" : version,
        };
    }

    private ICollection<CalloutConfiguration> Callouts()
    {
        var settings = store.Load();
        var callouts = new List<CalloutConfiguration>();
        if (!string.IsNullOrEmpty(store.ApiKeyFromEnvironment))
        {
            callouts.Add(Callout(LocalizationService.GetString("supertext.settings.apikey.environment"), CalloutType.QuickTip));
        }
        else if (!string.IsNullOrEmpty(settings.ProtectedApiKey))
        {
            callouts.Add(Callout(LocalizationService.GetString("supertext.settings.apikey.stored"), CalloutType.QuickTip));
        }
        var check = reporting.LastCheck();
        if (check is not null || string.IsNullOrEmpty(store.ApiKeyInEffect(settings)))
        {
            var message = Messages.ForKeyCheck(check ?? new PluginHealth.KeyCheck(PluginHealth.KeyCheckStatus.Missing, string.Empty, null, null, string.Empty));
            var text = Format(message);
            if (check is not null && !string.IsNullOrEmpty(check.CheckedAt))
            {
                text += " " + string.Format(System.Globalization.CultureInfo.CurrentCulture, LocalizationService.GetString("supertext.keycheck.checkedat"), CheckedAt(check.CheckedAt));
            }
            callouts.Add(Callout(text, check?.Status == PluginHealth.KeyCheckStatus.Ok ? CalloutType.QuickTip : CalloutType.FriendlyWarning));
        }
        var forced = VersionReports.EnvironmentOverride();
        if (forced is not null)
        {
            callouts.Add(Callout(LocalizationService.GetString(forced.Value ? "supertext.settings.reports.forcedon" : "supertext.settings.reports.forcedoff"), CalloutType.QuickTip));
        }
        var releaseUrl = PackageVersion.ReleaseUrl(PackageVersion.Current);
        if (releaseUrl is not null)
        {
            callouts.Add(Callout(string.Format(System.Globalization.CultureInfo.CurrentCulture, LocalizationService.GetString("supertext.settings.version.release"), PackageVersion.Current, releaseUrl), CalloutType.QuickTip));
        }
        return callouts;
    }

    private static CalloutConfiguration Callout(string html, CalloutType type)
        => new() { Content = html, ContentAsHtml = true, Type = type, Placement = CalloutPlacement.OnDesk };

    private void AddKeyCheckMessage(ICommandResponse response, PluginHealth.KeyCheck check)
    {
        var text = Format(Messages.ForKeyCheck(check));
        if (check.Status == PluginHealth.KeyCheckStatus.Ok)
        {
            response.AddSuccessMessage(PlainText.FromHtml(text));
        }
        else
        {
            response.AddWarningMessage(PlainText.FromHtml(text));
        }
    }

    private string Format(Message message)
        => message.Args.Length == 0
            ? LocalizationService.GetString(message.Key)
            : string.Format(System.Globalization.CultureInfo.CurrentCulture, LocalizationService.GetString(message.Key), message.Args);

    private static string CheckedAt(string iso)
        => DateTimeOffset.TryParse(iso, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal, out var time)
            ? time.ToUniversalTime().ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture) + " UTC"
            : iso;

    private async Task<bool> CanUpdate()
    {
        var evaluator = await GetPagePermissionEvaluator();
        return evaluator is null || (await evaluator(SystemPermissions.UPDATE)).Succeeded;
    }
}
