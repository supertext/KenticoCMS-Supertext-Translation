using System.Reflection;
using CMS.Core;
using Microsoft.AspNetCore.Http;
using Supertext.Kentico.Xperience.Translation.Core;
using Supertext.Kentico.Xperience.Translation.PluginHealth;

namespace Supertext.Kentico.Xperience.Translation.Services;

/// <summary>
/// Runs Supertext Plugin Health's reporter (<see cref="VersionReports"/>) with what Xperience knows and keeps its
/// state in the settings (<see cref="SupertextSettings.ReporterState"/>):
/// <list type="bullet">
/// <item><see cref="AfterSettingsSavedAsync"/> when the settings are saved (the result is shown there),</item>
/// <item><see cref="OnRequest"/> when an editor opens a Supertext tab or translates, in the background,</item>
/// <item><see cref="AuthenticationFailed"/> when Supertext rejects the key during a translation,</item>
/// <item><see cref="SendConfigurationAsync"/> for the <b>Send configuration to Supertext</b> button.</item>
/// </list>
/// Nothing here throws into a request: Plugin Health never throws, and storage errors go to the event log.
/// </summary>
public sealed class SupertextReporting(
    SettingsStore store,
    ContentLanguages languages,
    IHttpContextAccessor httpContextAccessor,
    IEventLogService eventLog)
{
    /// <summary>One reporter run at a time per process, so two requests don't report the same change twice.</summary>
    private static readonly SemaphoreSlim Gate = new(1, 1);

    /// <summary>The running Xperience by Kentico version (the CMS.Core assembly the site runs).</summary>
    public static string XperienceVersion { get; } = PackageVersion.Normalize(
        typeof(Service).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
        ?? typeof(Service).Assembly.GetName().Version?.ToString(3));

    /// <summary>The setting combined with <c>SUPERTEXT_VERSION_REPORTS</c>.</summary>
    public static bool Enabled(SupertextSettings settings) => VersionReports.Enabled(settings.SendVersionInformation);

    /// <summary>The installation's base URL: <c>SUPERTEXT_SITE_URL</c> / <c>Supertext:SiteUrl</c>, else the current request's address.</summary>
    public string SiteUrl()
    {
        var request = httpContextAccessor.HttpContext?.Request;
        return VersionReports.SiteUrl(store.SiteUrl, request?.Scheme, request?.Host.Value, request?.PathBase.Value);
    }

    /// <summary>The latest stored key check, or null.</summary>
    public KeyCheck LastCheck()
    {
        try
        {
            return ReporterState.FromJson(store.Load().ReporterState).KeyCheck;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>The settings were saved: checks the key in effect, reports <c>installed</c> or <c>settings_saved</c>, stores the new state.</summary>
    public Task<ReporterResult> AfterSettingsSavedAsync() => RunAsync(ReporterAction.AfterSettingsSaved, SiteUrl());

    /// <summary>An administration request ran the package: version report and key check in the background.</summary>
    public void OnRequest() => InBackground(ReporterAction.OnRequest, 0);

    /// <summary>Supertext rejected the key during a translation (401/403): the key check becomes <c>invalid</c>, reported once.</summary>
    public void AuthenticationFailed(int? httpStatus) => InBackground(ReporterAction.AuthenticationFailed, httpStatus ?? 401);

    private void InBackground(ReporterAction action, int httpStatus)
    {
        var siteUrl = SiteUrl();
        if (siteUrl is null)
        {
            return;
        }
        _ = Task.Run(() => RunAsync(action, siteUrl, httpStatus));
    }

    /// <summary>Runs one action with the stored state and stores the state if it changed. Never throws.</summary>
    public async Task<ReporterResult> RunAsync(ReporterAction action, string siteUrl, int httpStatus = 401)
    {
        if (siteUrl is null)
        {
            return null;
        }
        await Gate.WaitAsync();
        try
        {
            var settings = store.Load();
            var state = ReporterState.FromJson(settings.ReporterState);
            var result = await VersionReports.RunAsync(action, Context(settings, siteUrl), state, store.ApiKeyInEffect(settings), httpStatus);
            await StoreAsync(state, result);
            return result;
        }
        catch (Exception e)
        {
            eventLog.LogException(nameof(SupertextReporting), "VERSION_REPORT", e);
            return null;
        }
        finally
        {
            Gate.Release();
        }
    }

    /// <summary>
    /// <b>Send configuration to Supertext</b>: one <c>extensions</c> report now, with the installed Xperience
    /// integration packages and the language mapping. Null with reports off or no site URL. Never throws.
    /// </summary>
    public async Task<ReporterResult> SendConfigurationAsync()
    {
        var siteUrl = SiteUrl();
        await Gate.WaitAsync();
        try
        {
            var settings = store.Load();
            if (!Enabled(settings) || siteUrl is null)
            {
                return null;
            }
            var mapping = new List<PluginHealth.LanguageMapping>();
            foreach (var entry in await languages.AllAsync())
            {
                mapping.Add(new PluginHealth.LanguageMapping(entry.Language.Code, Core.LanguageMapping.TargetOrNull(entry.Language, settings.LanguageMapping)));
            }
            var state = ReporterState.FromJson(settings.ReporterState);
            var result = await VersionReports.SendConfigurationAsync(Context(settings, siteUrl), state, InstalledPackages(), mapping);
            await StoreAsync(state, result);
            return result;
        }
        catch (Exception e)
        {
            eventLog.LogException(nameof(SupertextReporting), "SEND_CONFIGURATION", e);
            return null;
        }
        finally
        {
            Gate.Release();
        }
    }

    /// <summary>
    /// The Xperience integrations the application runs: loaded assemblies named <c>Kentico.Xperience.*</c>,
    /// <c>XperienceCommunity.*</c> or <c>*.Xperience.*</c>, without Xperience's own (they carry Xperience's
    /// version) and without this package.
    /// </summary>
    public static IEnumerable<Extension> InstalledPackages()
    {
        var own = typeof(SupertextReporting).Assembly.GetName().Name;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            var name = assembly.GetName().Name;
            if (name is null || name == own || assembly.IsDynamic || !IsXperienceIntegration(name))
            {
                continue;
            }
            var version = PackageVersion.Normalize(assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? assembly.GetName().Version?.ToString(3));
            if (version == XperienceVersion || !seen.Add(name))
            {
                continue;
            }
            yield return new Extension(name, string.IsNullOrEmpty(version) ? null : version, true, "package");
        }
    }

    /// <summary>Whether an assembly name looks like an Xperience integration (see <see cref="InstalledPackages"/>).</summary>
    public static bool IsXperienceIntegration(string assemblyName)
        => assemblyName.StartsWith("Kentico.Xperience.", StringComparison.OrdinalIgnoreCase)
            || assemblyName.StartsWith("XperienceCommunity.", StringComparison.OrdinalIgnoreCase)
            || assemblyName.Contains(".Xperience.", StringComparison.OrdinalIgnoreCase);

    private ReportingContext Context(SupertextSettings settings, string siteUrl)
        => new(Enabled(settings), siteUrl, PackageVersion.Current, XperienceVersion, store.Endpoint);

    private async Task StoreAsync(ReporterState before, ReporterResult result)
    {
        if (result is null || result.State.ToJson() == before.ToJson())
        {
            return;
        }
        try
        {
            await store.UpdateAsync(s => s.ReporterState = result.State.ToJson());
        }
        catch (Exception e)
        {
            eventLog.LogException(nameof(SupertextReporting), "STORE_STATE", e);
        }
    }
}
