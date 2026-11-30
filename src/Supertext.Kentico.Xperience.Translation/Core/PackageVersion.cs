using System.Reflection;
using System.Text.RegularExpressions;

namespace Supertext.Kentico.Xperience.Translation.Core;

/// <summary>
/// The package's version, read from the assembly (set by <c>&lt;Version&gt;</c> in the .csproj, the official
/// version source), so there is no second copy to keep in sync.
/// </summary>
public static partial class PackageVersion
{
    /// <summary>The GitHub repository name: <c>plugin.name</c> in version reports and the ping answer.</summary>
    public const string RepositoryName = "KenticoCMS-Supertext-Translation";

    public const string ReleasesUrl = "https://github.com/Supertext/KenticoCMS-Supertext-Translation/releases/tag/v";

    /// <summary>The version without build metadata, e.g. "0.1.0".</summary>
    public static string Current { get; } = Normalize(
        typeof(PackageVersion).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
        ?? typeof(PackageVersion).Assembly.GetName().Version?.ToString(3));

    /// <summary>Strips the "+commit" build metadata the SDK appends; empty for null.</summary>
    public static string Normalize(string version)
    {
        if (string.IsNullOrWhiteSpace(version))
        {
            return string.Empty;
        }
        var plus = version.IndexOf('+');
        return (plus >= 0 ? version[..plus] : version).Trim();
    }

    /// <summary>The GitHub release page for a release version (X.Y.Z), otherwise null.</summary>
    public static string ReleaseUrl(string version)
        => version is not null && ReleasePattern().IsMatch(version) ? ReleasesUrl + version : null;

    [GeneratedRegex(@"^\d+\.\d+\.\d+$")]
    private static partial Regex ReleasePattern();
}
