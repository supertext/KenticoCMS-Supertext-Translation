using CMS;
using CMS.Base;
using CMS.Core;
using CMS.DataEngine;
using CMS.Localization;
using Microsoft.Extensions.DependencyInjection;
using Supertext.Kentico.Xperience.Translation;
using Supertext.Kentico.Xperience.Translation.Services;

[assembly: RegisterModule(typeof(SupertextTranslationModule))]

// The package's UI texts in English, German, French and Italian (SupertextResources*.resx). Registered for the
// admin cultures Xperience projects usually offer; a regional culture falls back to its language (de-CH → de).
[assembly: RegisterLocalizationResource(typeof(SupertextResources),
    "en-us", "en", "en-gb", "en-ch",
    "de", "de-de", "de-ch", "de-at", "de-li",
    "fr", "fr-fr", "fr-ch", "fr-be",
    "it", "it-it", "it-ch")]

namespace Supertext.Kentico.Xperience.Translation;

/// <summary>
/// Registers the package with Xperience: its services (no change to <c>Program.cs</c> needed) and, on start,
/// the hidden settings key and the reviewed-translation table. The administration pages register themselves with their <c>UIPage</c> attributes.
/// </summary>
internal sealed class SupertextTranslationModule() : Module("Supertext.Kentico.Xperience.Translation")
{
    protected override void OnPreInit(ModulePreInitParameters parameters)
    {
        base.OnPreInit(parameters);
        parameters.Services.AddSupertextTranslation();
    }

    protected override void OnInit(ModuleInitParameters parameters)
    {
        base.OnInit(parameters);
        var services = parameters.Services;
        ApplicationEvents.Initialized.Execute += (_, _) =>
        {
            services.GetRequiredService<SettingsStore>().EnsureKey();
            try
            {
                // The table for reviewed translations (Supertext_Review); created or extended on every start.
                services.GetRequiredService<Reviews.ReviewsInstaller>().Install();
            }
            catch (Exception e)
            {
                services.GetRequiredService<IEventLogService>().LogException(nameof(SupertextTranslationModule), "INSTALL", e);
            }
        };
    }
}

/// <summary>Marker type of the package's UI texts (<c>SupertextResources.resx</c> and its translations).</summary>
public sealed class SupertextResources
{
}
