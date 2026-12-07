using CMS.Core;
using CMS.DataEngine;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Supertext.Kentico.Xperience.Translation.Core;

namespace Supertext.Kentico.Xperience.Translation.Services;

/// <summary>
/// The settings in effect: <see cref="SupertextSettings"/> from the hidden settings key
/// <c>SupertextTranslationSettings</c> (created on first start), overridden by the environment
/// (<c>SUPERTEXT_API_KEY</c>, <c>SUPERTEXT_API_ENDPOINT</c>, <c>SUPERTEXT_SITE_URL</c>) or the application's
/// configuration (<c>Supertext:ApiKey</c>, <c>Supertext:Endpoint</c>, <c>Supertext:SiteUrl</c> in appsettings.json).
/// The stored API key is encrypted with ASP.NET Core data protection.
/// </summary>
public sealed class SettingsStore(
    IInfoProvider<SettingsKeyInfo> settingsKeyProvider,
    IDataProtectionProvider dataProtectionProvider,
    IConfiguration configuration,
    IEventLogService eventLog)
{
    /// <summary>Data protection purpose of the stored API key.</summary>
    public const string ProtectorPurpose = "Supertext.Kentico.Xperience.Translation.ApiKey";

    /// <summary>One writer at a time per process: settings and the reporter state live in the same key.</summary>
    private static readonly SemaphoreSlim Gate = new(1, 1);

    /// <summary>The API key from the environment or configuration, if set (then the settings page can't change it).</summary>
    public string ApiKeyFromEnvironment => FirstNonEmpty(Environment.GetEnvironmentVariable("SUPERTEXT_API_KEY"), configuration["Supertext:ApiKey"]);

    /// <summary>An API endpoint override (a stand-in, staging), else empty for Supertext's live API v2.</summary>
    public string Endpoint => SupertextApi.NormalizeEndpoint(FirstNonEmpty(Environment.GetEnvironmentVariable("SUPERTEXT_API_ENDPOINT"), configuration["Supertext:Endpoint"]));

    /// <summary>The installation's public base URL for version reports, if configured.</summary>
    public string SiteUrl => FirstNonEmpty(Environment.GetEnvironmentVariable("SUPERTEXT_SITE_URL"), configuration["Supertext:SiteUrl"]);

    /// <summary>Creates the hidden settings key if it doesn't exist yet (on application start). Never throws.</summary>
    public void EnsureKey()
    {
        try
        {
            if (settingsKeyProvider.Get(SupertextSettings.SettingsKeyName) is not null)
            {
                return;
            }
            settingsKeyProvider.Set(new SettingsKeyInfo
            {
                KeyName = SupertextSettings.SettingsKeyName,
                KeyDisplayName = "Supertext Translation settings",
                KeyDescription = "Settings of the Supertext Translation package (JSON). Edit them in Configuration → Supertext Translation.",
                KeyType = "string",
                KeyValue = new SupertextSettings().ToJson(),
                KeyIsCustom = true,
                KeyIsHidden = true,
            });
        }
        catch (Exception e)
        {
            eventLog.LogException(nameof(SettingsStore), "ENSURE_KEY", e);
        }
    }

    /// <summary>The stored settings (defaults if none are stored yet).</summary>
    public SupertextSettings Load()
        => SupertextSettings.FromJson(settingsKeyProvider.Get(SupertextSettings.SettingsKeyName)?.KeyValue);

    /// <summary>Loads the settings, applies <paramref name="change"/> and stores them, one writer at a time.</summary>
    public async Task<SupertextSettings> UpdateAsync(Action<SupertextSettings> change)
    {
        await Gate.WaitAsync();
        try
        {
            EnsureKey();
            var key = settingsKeyProvider.Get(SupertextSettings.SettingsKeyName)
                ?? throw new InvalidOperationException($"The settings key {SupertextSettings.SettingsKeyName} couldn't be created.");
            var settings = SupertextSettings.FromJson(key.KeyValue);
            change(settings);
            key.KeyValue = settings.ToJson();
            settingsKeyProvider.Set(key);
            return settings;
        }
        finally
        {
            Gate.Release();
        }
    }

    /// <summary>A key as entered → encrypted for storage; null for blank.</summary>
    public string Protect(string apiKey)
    {
        var key = SupertextApi.NormalizeApiKey(apiKey);
        return key.Length == 0 ? null : dataProtectionProvider.CreateProtector(ProtectorPurpose).Protect(key);
    }

    /// <summary>The stored key decrypted; empty if none or if it can't be decrypted (lost data protection keys).</summary>
    public string Unprotect(string protectedKey)
    {
        if (string.IsNullOrWhiteSpace(protectedKey))
        {
            return string.Empty;
        }
        try
        {
            return dataProtectionProvider.CreateProtector(ProtectorPurpose).Unprotect(protectedKey);
        }
        catch (Exception e)
        {
            // Happens when the data protection keys were lost (e.g. a new container without them).
            eventLog.LogWarning(nameof(SettingsStore), "API_KEY_UNREADABLE",
                "The stored Supertext API key couldn't be decrypted (the ASP.NET Core data protection keys changed). Enter it again in Configuration → Supertext Translation. " + e.Message);
            return string.Empty;
        }
    }

    /// <summary>The reviewed-translation webhook's secret (<c>whsec_…</c>) → encrypted for storage; null for blank.</summary>
    public string ProtectWebhookSecret(string secret)
        => string.IsNullOrWhiteSpace(secret) ? null : dataProtectionProvider.CreateProtector(WebhookSecretPurpose).Protect(secret.Trim());

    /// <summary>The webhook secret decrypted; empty if none or if it can't be decrypted (then the next order registers a new webhook).</summary>
    public string UnprotectWebhookSecret(string protectedSecret)
    {
        if (string.IsNullOrWhiteSpace(protectedSecret))
        {
            return string.Empty;
        }
        try
        {
            return dataProtectionProvider.CreateProtector(WebhookSecretPurpose).Unprotect(protectedSecret);
        }
        catch (Exception)
        {
            return string.Empty;
        }
    }

    /// <summary>The data protection purpose of the webhook secret.</summary>
    public const string WebhookSecretPurpose = "Supertext.Kentico.Xperience.Translation.ReviewWebhook";

    /// <summary>The key in effect: the environment/configuration, else the stored one (empty if none).</summary>
    public string ApiKeyInEffect(SupertextSettings settings)
        => SupertextApi.NormalizeApiKey(FirstNonEmpty(ApiKeyFromEnvironment, Unprotect(settings?.ProtectedApiKey)));

    /// <summary>Key and endpoint for a translation or key check.</summary>
    public SupertextConnection Connection(SupertextSettings settings) => new(ApiKeyInEffect(settings), Endpoint);

    private static string FirstNonEmpty(params string[] values)
        => values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v))?.Trim() ?? string.Empty;
}
