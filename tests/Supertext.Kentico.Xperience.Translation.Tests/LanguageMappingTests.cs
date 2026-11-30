using Supertext.Kentico.Xperience.Translation.Core;
using Supertext.Kentico.Xperience.Translation.Sdk.V1;
using Xunit;

namespace Supertext.Kentico.Xperience.Translation.Tests;

/// <summary>Content languages → Supertext codes: the stored choice, else the culture's exact match, else the SDK default.</summary>
public class LanguageMappingTests
{
    private static readonly Dictionary<string, string> None = [];

    [Theory]
    [InlineData("en", "en-US", "en-US")]
    [InlineData("german", "de-CH", "de-CH")]
    [InlineData("de", "", "de-DE")]
    [InlineData("de", "de-DE", "de-DE")]
    [InlineData("es", "es-ES", "es")]
    [InlineData("chinese", "zh-TW", "zh-Hant")]
    [InlineData("fr", "fr_CH", "fr-CH")]
    public void Target_by_culture_then_default(string name, string culture, string expected)
        => Assert.Equal(expected, LanguageMapping.Target(new ContentLanguage(name, culture, name), None));

    [Fact]
    public void Stored_choice_wins_and_is_keyed_by_code_name()
    {
        var mapping = new Dictionary<string, string> { ["German"] = "gsw-u-sd-chzh" };
        Assert.Equal("gsw-u-sd-chzh", LanguageMapping.Target(new ContentLanguage("german", "de-CH", "German"), mapping));
        Assert.Equal("de-CH", LanguageMapping.Target(new ContentLanguage("swiss", "de-CH", "Swiss"), mapping));
    }

    [Theory]
    [InlineData("irish-english", "en-IE")]
    [InlineData("liechtenstein", "de-LI")]
    [InlineData("gsw", "")]
    public void Languages_without_a_default_need_a_choice(string name, string culture)
    {
        var language = new ContentLanguage(name, culture, name);
        var error = Assert.Throws<SupertextException>(() => LanguageMapping.Target(language, None));
        Assert.Equal("unsupported_language", error.Code);
        Assert.Null(LanguageMapping.TargetOrNull(language, None));
        Assert.Null(LanguageMapping.SuggestTarget(language));
    }

    [Theory]
    [InlineData("en", "en-US", "en")]
    [InlineData("german", "de-CH", "de")]
    [InlineData("chinese", "zh-Hant-TW", "zh")]
    public void Source_is_the_bare_language(string name, string culture, string expected)
        => Assert.Equal(expected, LanguageMapping.Source(new ContentLanguage(name, culture, name), None));

    [Fact]
    public void Mapped_source_is_sent_in_its_source_form()
        => Assert.Equal("gsw", LanguageMapping.Source(new ContentLanguage("swiss", "de-CH", "Swiss"), new Dictionary<string, string> { ["swiss"] = "gsw-u-sd-chzh" }));

    [Theory]
    [InlineData("de-CH", "more", Politeness.More)]
    [InlineData("fr-FR", "less", Politeness.Less)]
    [InlineData("en-US", "more", Politeness.Default)]
    [InlineData("gsw-u-sd-chbe", "less", Politeness.Default)]
    [InlineData("de-DE", "default", Politeness.Default)]
    [InlineData("xx-new", "more", Politeness.More)]
    public void Politeness_only_where_Supertext_offers_it(string target, string setting, Politeness expected)
        => Assert.Equal(expected, LanguageMapping.PolitenessFor(target, setting));

    [Fact]
    public void Clean_drops_blank_entries()
    {
        var cleaned = LanguageMapping.Clean(new Dictionary<string, string> { ["de"] = " de-CH ", [""] = "fr-FR", ["it"] = " " });
        Assert.Equal(new Dictionary<string, string> { ["de"] = "de-CH" }, cleaned);
        Assert.Equal("de-CH", cleaned["DE"]);
    }

    [Fact]
    public void Options_are_sorted_by_name()
    {
        var names = LanguageMapping.TargetOptions.Select(t => t.Name).ToList();
        Assert.Equal(names.Order(StringComparer.Ordinal), names);
        Assert.Contains(LanguageMapping.TargetOptions, t => t.Code == "de-CH");
    }
}
