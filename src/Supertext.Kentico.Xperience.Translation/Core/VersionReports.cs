using Supertext.Kentico.Xperience.Translation.PluginHealth;
using V2 = Supertext.Sdk.V2;

namespace Supertext.Kentico.Xperience.Translation.Core;

/// <summary>What the reporter is asked to do (Plugin Health → <i>When a plugin reports</i>).</summary>
public enum ReporterAction
{
    /// <summary>The settings were saved: check the key, report <c>installed</c> or <c>settings_saved</c>.</summary>
    AfterSettingsSaved,

    /// <summary>An administration request ran the package: check a changed key, report what changed.</summary>
    OnRequest,

    /// <summary>A translation was rejected with 401/403.</summary>
    AuthenticationFailed,
}

/// <summary>What the reporter needs to know about the installation.</summary>
/// <param name="Enabled">The setting combined with <c>SUPERTEXT_VERSION_REPORTS</c> (<see cref="VersionReports.Enabled(bool)"/>).</param>
/// <param name="SiteUrl">The administration's base URL (<see cref="VersionReports.SiteUrl"/>).</param>
/// <param name="PackageVersion">From the assembly (<see cref="Core.PackageVersion.Current"/>).</param>
/// <param name="XperienceVersion">The running Xperience by Kentico version.</param>
/// <param name="Endpoint">The Supertext API endpoint in effect (empty = live API v2), for the key check.</param>
public sealed record ReportingContext(bool Enabled, string SiteUrl, string PackageVersion, string XperienceVersion, string Endpoint)
{
    /// <summary>For tests: the report URL (else <c>SUPERTEXT_REPORT_URL</c> or the live dashboard).</summary>
    public string ReportUrl { get; init; }

    /// <summary>For tests: the HttpClient for the key check and the report.</summary>
    public HttpClient HttpClient { get; init; }

    /// <summary>For tests: the clock.</summary>
    public TimeProvider TimeProvider { get; init; }
}

/// <summary>
/// The package's side of Supertext Plugin Health: version reports, the automatic API key check and the callback
/// ping. The protocol is Plugin Health's (<see cref="InstallationReporter"/>, <see cref="PingResponse"/>, bundled
/// in <c>lib/supertext-plugin-health</c>), the key check the SDK's API v2 <c>CheckApiKeyAsync</c> (<c>GET account</c>);
/// this class only supplies what Xperience knows. No Xperience dependency (unit-tested);
/// <c>Services/SupertextReporting</c> stores the state and runs it.
/// </summary>
public static class VersionReports
{
    /// <summary><c>plugin.name</c> and the ping answer: the plugin's slug, its GitHub repository name in lower case (integrations-demo-assets → DEMOS.md).</summary>
    public const string PluginSlug = "kenticocms-supertext-translation";

    /// <summary><c>system.name</c>, in Kentico's own spelling.</summary>
    public const string SystemName = "Xperience by Kentico";

    /// <summary>The public ping route below the site's base URL.</summary>
    public const string PingPath = "supertext/ping";

    /// <summary>Whether reports are on: <c>SUPERTEXT_VERSION_REPORTS</c> (0/false/off/no, 1/true/on/yes) wins over the setting.</summary>
    public static bool Enabled(bool setting) => Reporting.ReportsEnabled(setting);

    /// <summary>Like <see cref="Enabled(bool)"/>, with the environment value passed in (tests).</summary>
    public static bool Enabled(bool setting, string environment) => Reporting.ReportsEnabled(setting, environment);

    /// <summary>What <c>SUPERTEXT_VERSION_REPORTS</c> forces (true/false), or null when it isn't set or not a known value.</summary>
    public static bool? EnvironmentOverride(string environment = null)
    {
        environment ??= Environment.GetEnvironmentVariable("SUPERTEXT_VERSION_REPORTS");
        return Reporting.ReportsEnabled(false, environment) ? true
            : Reporting.ReportsEnabled(true, environment) ? null
            : false;
    }

    /// <summary>
    /// The base URL of the installation: <c>SUPERTEXT_SITE_URL</c> / <c>Supertext:SiteUrl</c> when it is an
    /// absolute http(s) URL, else the address of the administration request (scheme, host, path base).
    /// No trailing slash; null if neither is known.
    /// </summary>
    public static string SiteUrl(string configuredBaseUrl, string scheme, string host, string pathBase)
    {
        var configured = (configuredBaseUrl ?? string.Empty).Trim();
        if (Uri.TryCreate(configured, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
        {
            return configured.TrimEnd('/');
        }
        if (string.IsNullOrWhiteSpace(host))
        {
            return null;
        }
        var safeScheme = string.Equals(scheme, "https", StringComparison.OrdinalIgnoreCase) ? "https" : "http";
        return (safeScheme + "://" + host + (pathBase ?? string.Empty)).TrimEnd('/');
    }

    /// <summary>The absolute URL of the ping route for a site URL.</summary>
    public static string CallbackUrl(string siteUrl) => siteUrl.TrimEnd('/') + "/" + PingPath;

    /// <summary>The ping route's answer: status, headers and body exactly as Plugin Health returns them (404 while reports are off).</summary>
    public static PingResponse Ping(string challenge, bool enabled) => PingResponse.For(challenge, PluginSlug, enabled);

    /// <summary>The Plugin Health reporter for this installation, with the SDK's API v2 key check.</summary>
    /// <param name="languages">The language mapping, for <see cref="SendConfigurationAsync"/> only.</param>
    public static InstallationReporter CreateReporter(ReportingContext context, IReadOnlyList<PluginHealth.LanguageMapping> languages = null)
    {
        var options = SupertextApi.Options(context.Endpoint, context.HttpClient, context.TimeProvider);
        return new InstallationReporter(new ReporterOptions
        {
            Enabled = context.Enabled,
            SiteUrl = context.SiteUrl,
            Plugin = new NameVersion(PluginSlug, string.IsNullOrEmpty(context.PackageVersion) ? "0.0.0" : context.PackageVersion),
            System = new NameVersion(SystemName, string.IsNullOrEmpty(context.XperienceVersion) ? null : context.XperienceVersion),
            SdkVersion = Supertext.Sdk.SdkInfo.Version,
            CallbackUrl = CallbackUrl(context.SiteUrl),
            ReportUrl = context.ReportUrl,
            KeyChecker = KeyChecker.FromDelegates(
                async (key, ct) =>
                {
                    var c = await new V2.SupertextClient(key, options).CheckApiKeyAsync(ct);
                    return new KeyCheck(c.Status, c.CheckedAt, c.HttpStatus, c.ErrorCode, c.Fingerprint);
                },
                V2.SupertextClient.FingerprintOf),
            HttpClient = context.HttpClient,
            TimeProvider = context.TimeProvider,
            Languages = languages is null ? null : () => languages,
        });
    }

    /// <summary>
    /// "Send configuration to Supertext": one <c>extensions</c> report with the installed packages and the
    /// language mapping, sent now (also within the hour after a failed report). Nothing with reports off.
    /// Never throws: on any error the state is returned unchanged with no event.
    /// </summary>
    public static async Task<ReporterResult> SendConfigurationAsync(ReportingContext context, ReporterState state, IEnumerable<Extension> extensions, IReadOnlyList<PluginHealth.LanguageMapping> languages)
    {
        state ??= ReporterState.Empty;
        try
        {
            return await CreateReporter(context, languages).SendExtensionsAsync(state, extensions);
        }
        catch (Exception)
        {
            return new ReporterResult(state, state.KeyCheck, null, false);
        }
    }

    /// <summary>Runs one reporter action on the stored state. Never throws: on any error the state is returned unchanged with no event.</summary>
    /// <param name="apiKey">The key in effect (it never leaves the package; only its fingerprint is kept).</param>
    /// <param name="httpStatus">For <see cref="ReporterAction.AuthenticationFailed"/>: 401 or 403.</param>
    public static async Task<ReporterResult> RunAsync(ReporterAction action, ReportingContext context, ReporterState state, string apiKey, int httpStatus = 401)
    {
        state ??= ReporterState.Empty;
        try
        {
            var reporter = CreateReporter(context);
            return action switch
            {
                ReporterAction.AfterSettingsSaved => await reporter.AfterSettingsSavedAsync(state, apiKey),
                ReporterAction.AuthenticationFailed => await reporter.AuthenticationFailedAsync(state, apiKey, httpStatus is 401 or 403 ? httpStatus : 401),
                _ => await reporter.OnRequestAsync(state, apiKey),
            };
        }
        catch (Exception)
        {
            return new ReporterResult(state, state.KeyCheck, null, false);
        }
    }
}
