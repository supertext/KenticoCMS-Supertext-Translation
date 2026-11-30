using System.Globalization;
using System.Resources;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xunit;

namespace Supertext.Kentico.Xperience.Translation.Tests;

/// <summary>
/// The package's UI texts (SupertextResources.resx = English, .de/.fr/.it): every key the code uses exists, every
/// language has the same keys, placeholders, tags and URLs as English, and the compiled resources fall back from
/// regional admin cultures (de-CH → de).
/// </summary>
public sealed partial class LocalizationTests
{
    private static readonly string PackageDir = FindPackageDir();

    public static TheoryData<string> Languages => new() { "de", "fr", "it" };

    [Fact]
    public void Every_key_the_code_uses_exists_and_none_is_stale()
    {
        var english = Read(string.Empty);
        var used = Directory.EnumerateFiles(PackageDir, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
            .SelectMany(f => KeyRegex().Matches(File.ReadAllText(f)).Select(m => m.Groups["key"].Value))
            .ToHashSet();
        Assert.Empty(used.Except(english.Keys));
        Assert.Empty(english.Keys.Except(used));
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void Same_keys_placeholders_tags_and_urls_as_english(string language)
    {
        var english = Read(string.Empty);
        var translated = Read("." + language);
        Assert.Equal(english.Keys.Order(), translated.Keys.Order());
        var wrong = english
            .Where(e => string.IsNullOrWhiteSpace(translated[e.Key]) || !Signature(e.Value).SequenceEqual(Signature(translated[e.Key])))
            .Select(e => $"{e.Key}: {translated[e.Key]}")
            .ToList();
        Assert.True(wrong.Count == 0, $"{language} changes placeholders, tags or URLs:\n" + string.Join("\n", wrong));
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void Formal_address_and_supertext_untranslated(string language)
    {
        var translated = Read("." + language);
        Assert.Equal("Supertext Translation", translated["supertext.app.name"]);
        var informal = language switch
        {
            "de" => new Regex(@"\b(du|dich|dein|deine)\b"),
            "fr" => new Regex(@"\b(tu|toi|ton|ta|tes)\b"),
            _ => new Regex(@"\b(tuo|tua|ti)\b"),
        };
        // The politeness option names the informal forms on purpose.
        var offenders = translated.Where(t => t.Key != "supertext.settings.politeness.less" && t.Key != "supertext.settings.politeness.more" && informal.IsMatch(t.Value)).Select(t => t.Key).ToList();
        Assert.Empty(offenders);
    }

    [Theory]
    [InlineData("de-CH", "Einstellungen")]
    [InlineData("de", "Einstellungen")]
    [InlineData("fr-FR", "Paramètres")]
    [InlineData("it-CH", "Impostazioni")]
    [InlineData("en-US", "Settings")]
    [InlineData("es-ES", "Settings")]
    public void Compiled_resources_fall_back_to_the_language(string culture, string expected)
    {
        var manager = new ResourceManager(typeof(SupertextResources).FullName!, typeof(SupertextResources).Assembly);
        Assert.Equal(expected, manager.GetString("supertext.settings.page", CultureInfo.GetCultureInfo(culture)));
    }

    private static Dictionary<string, string> Read(string suffix)
        => XDocument.Load(Path.Combine(PackageDir, $"SupertextResources{suffix}.resx"))
            .Root!.Elements("data")
            .ToDictionary(d => d.Attribute("name")!.Value, d => d.Element("value")!.Value);

    /// <summary>Placeholders, HTML tags and URLs, sorted.</summary>
    private static IEnumerable<string> Signature(string text)
        => SignatureRegex().Matches(text).Select(m => m.Value).Order(StringComparer.Ordinal);

    private static string FindPackageDir()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "Supertext.Kentico.Xperience.Translation")))
        {
            dir = dir.Parent;
        }
        return Path.Combine(dir!.FullName, "src", "Supertext.Kentico.Xperience.Translation");
    }

    [GeneratedRegex(@"\{\d+\}|<[^>]+>|https?://[^\s""<)]+")]
    private static partial Regex SignatureRegex();

    [GeneratedRegex(@"[""$](?<key>supertext\.[a-z0-9.]+)[""$]")]
    private static partial Regex KeyRegex();
}
