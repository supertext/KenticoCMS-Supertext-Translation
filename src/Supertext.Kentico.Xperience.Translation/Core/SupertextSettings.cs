using System.Text.Json;
using System.Text.Json.Serialization;

namespace Supertext.Kentico.Xperience.Translation.Core;

/// <summary>
/// The package's settings (Configuration → Supertext Translation), stored as JSON in the hidden settings key
/// <c>SupertextTranslationSettings</c>. The API key is encrypted with ASP.NET Core data protection.
/// </summary>
public sealed class SupertextSettings
{
    /// <summary>The settings key that holds this object as JSON.</summary>
    public const string SettingsKeyName = "SupertextTranslationSettings";

    private static readonly JsonSerializerOptions Json = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        PropertyNameCaseInsensitive = true,
    };

    /// <summary>The API v2 key, encrypted (<c>Services/SettingsStore</c>); null if none is stored.</summary>
    public string ProtectedApiKey { get; set; }

    /// <summary>"default", "more" (formal) or "less" (informal).</summary>
    public string Politeness { get; set; } = "default";

    /// <summary>Content language code name → Supertext target code. A language that isn't listed uses its suggested code.</summary>
    public Dictionary<string, string> LanguageMapping { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>"Send version information to Supertext" (on by default; <c>SUPERTEXT_VERSION_REPORTS=0</c> overrides it).</summary>
    public bool SendVersionInformation { get; set; } = true;

    /// <summary>Supertext Plugin Health's reporter state (what was reported last, the latest key check) as JSON. Never contains the key.</summary>
    public string ReporterState { get; set; }

    /// <summary>The reviewed-translation webhook registered at Supertext (its id), or null.</summary>
    public string ReviewWebhookId { get; set; }

    /// <summary>The address the webhook calls.</summary>
    public string ReviewWebhookUrl { get; set; }

    /// <summary><see cref="ReviewLogic.KeyTag"/> of the API key the webhook was registered with (never the key).</summary>
    public string ReviewWebhookKeyTag { get; set; }

    /// <summary>The webhook's secret, encrypted (<c>Services/SettingsStore</c>).</summary>
    public string ProtectedReviewWebhookSecret { get; set; }

    /// <summary>The politeness value as stored, or "default" for anything unknown.</summary>
    [JsonIgnore]
    public string PolitenessOrDefault => Politeness is "more" or "less" ? Politeness : "default";

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    /// <summary>Settings from the stored JSON; defaults for null, empty or broken JSON.</summary>
    public static SupertextSettings FromJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return new SupertextSettings();
        }
        try
        {
            var settings = JsonSerializer.Deserialize<SupertextSettings>(json, Json) ?? new SupertextSettings();
            settings.LanguageMapping = new Dictionary<string, string>(
                Core.LanguageMapping.Clean(settings.LanguageMapping ?? []), StringComparer.OrdinalIgnoreCase);
            return settings;
        }
        catch (JsonException)
        {
            return new SupertextSettings();
        }
    }
}
