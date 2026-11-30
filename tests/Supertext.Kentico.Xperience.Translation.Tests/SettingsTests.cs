using Supertext.Kentico.Xperience.Translation.Core;
using Xunit;

namespace Supertext.Kentico.Xperience.Translation.Tests;

public class SettingsTests
{
    [Fact]
    public void Round_trip_and_defaults()
    {
        var settings = new SupertextSettings { ProtectedApiKey = "x", Politeness = "more", SendVersionInformation = false };
        settings.LanguageMapping["german"] = "de-CH";
        var copy = SupertextSettings.FromJson(settings.ToJson());
        Assert.Equal("x", copy.ProtectedApiKey);
        Assert.Equal("more", copy.PolitenessOrDefault);
        Assert.False(copy.SendVersionInformation);
        Assert.Equal("de-CH", copy.LanguageMapping["GERMAN"]);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("{broken")]
    public void Missing_or_broken_json_gives_defaults(string json)
    {
        var settings = SupertextSettings.FromJson(json);
        Assert.Null(settings.ProtectedApiKey);
        Assert.Equal("default", settings.PolitenessOrDefault);
        Assert.True(settings.SendVersionInformation);
        Assert.Empty(settings.LanguageMapping);
    }

    [Theory]
    [InlineData("0.1.0+abc123", "0.1.0")]
    [InlineData(" 1.0.0 ", "1.0.0")]
    [InlineData(null, "")]
    public void Version_without_build_metadata(string version, string expected)
        => Assert.Equal(expected, PackageVersion.Normalize(version));

    [Fact]
    public void Release_link_only_for_release_versions()
    {
        Assert.Equal("https://github.com/Supertext/KenticoCMS-Supertext-Translation/releases/tag/v1.2.3", PackageVersion.ReleaseUrl("1.2.3"));
        Assert.Null(PackageVersion.ReleaseUrl("1.2.3-beta"));
        Assert.Matches(@"^\d+\.\d+\.\d+", PackageVersion.Current);
    }
}
