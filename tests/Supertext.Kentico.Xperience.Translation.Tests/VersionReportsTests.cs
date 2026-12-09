using System.Net;
using System.Text.Json.Nodes;
using Supertext.Kentico.Xperience.Translation.Core;
using Supertext.Kentico.Xperience.Translation.PluginHealth;
using Supertext.Kentico.Xperience.Translation.Services;
using Xunit;

namespace Supertext.Kentico.Xperience.Translation.Tests;

/// <summary>Supertext Plugin Health glue: setting, site URL, ping, when reports are sent. Fake HTTP, never the live API or dashboard.</summary>
public class VersionReportsTests
{
    private const string Key = "st_live_secret-test-key";

    [Theory]
    [InlineData(true, null, true)]
    [InlineData(false, null, false)]
    [InlineData(true, "0", false)]
    [InlineData(true, "off", false)]
    [InlineData(false, "1", true)]
    [InlineData(false, "maybe", false)]
    public void Setting_and_environment(bool setting, string environment, bool expected)
        => Assert.Equal(expected, VersionReports.Enabled(setting, environment));

    [Theory]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("0", false)]
    [InlineData("no", false)]
    [InlineData("true", true)]
    [InlineData("x", null)]
    public void Environment_override_for_the_settings_page(string environment, bool? expected)
        => Assert.Equal(expected, VersionReports.EnvironmentOverride(environment ?? string.Empty));

    [Theory]
    [InlineData("https://www.example.ch/", "http", "internal:8080", "", "https://www.example.ch")]
    [InlineData("", "https", "admin.example.ch", "/cms", "https://admin.example.ch/cms")]
    [InlineData("not a url", "http", "localhost:5000", null, "http://localhost:5000")]
    [InlineData(null, "ftp", "example.ch", "", "http://example.ch")]
    [InlineData(null, "https", "", "", null)]
    public void Site_url_from_the_setting_or_the_request(string configured, string scheme, string host, string pathBase, string expected)
        => Assert.Equal(expected, VersionReports.SiteUrl(configured, scheme, host, pathBase));

    [Fact]
    public void Ping_echoes_the_challenge_only_while_reports_are_on()
    {
        var ok = VersionReports.Ping("abcdefghijklmnop_-12", enabled: true);
        Assert.Equal(200, ok.Status);
        Assert.Equal("KenticoCMS-Supertext-Translation", JsonNode.Parse(ok.Body)!["plugin"]!.GetValue<string>());
        Assert.Equal("abcdefghijklmnop_-12", JsonNode.Parse(ok.Body)!["challenge"]!.GetValue<string>());
        Assert.Equal(400, VersionReports.Ping("short", enabled: true).Status);
        Assert.Equal(404, VersionReports.Ping("abcdefghijklmnop_-12", enabled: false).Status);
        Assert.Equal("https://www.example.ch/supertext/ping", VersionReports.CallbackUrl("https://www.example.ch/"));
    }

    [Fact]
    public async Task First_request_checks_the_key_with_api_v2_and_reports_installed_once()
    {
        var http = new FakeHttp();
        var context = Context(http, enabled: true);

        var first = await VersionReports.RunAsync(ReporterAction.OnRequest, context, ReporterState.Empty, Key);

        Assert.Equal(ReportEvents.Installed, first.Event);
        Assert.True(first.Sent);
        Assert.Equal(KeyCheckStatus.Ok, first.Check!.Status);
        Assert.Equal(["GET " + FakeHttp.Api + "account", "POST " + FakeHttp.ReportUrl], http.Requests);
        Assert.Equal("Bearer " + Key, http.Authorizations[0]);
        var report = JsonNode.Parse(http.Reports.Single())!;
        Assert.Equal("KenticoCMS-Supertext-Translation", report["plugin"]!["name"]!.GetValue<string>());
        Assert.Equal("Xperience by Kentico", report["system"]!["name"]!.GetValue<string>());
        Assert.Equal("31.11.0", report["system"]!["version"]!.GetValue<string>());
        Assert.Equal(Supertext.Sdk.SdkInfo.Version, report["sdk_version"]!.GetValue<string>());
        Assert.DoesNotContain(Key, http.Reports.Single());

        var second = await VersionReports.RunAsync(ReporterAction.OnRequest, context, first.State, Key);
        Assert.Null(second.Event);
        Assert.Equal(2, http.Requests.Count);
    }

    [Fact]
    public async Task Rejected_key_is_invalid()
    {
        var http = new FakeHttp { AccountStatus = HttpStatusCode.Unauthorized };
        var result = await VersionReports.RunAsync(ReporterAction.AfterSettingsSaved, Context(http, enabled: true), ReporterState.Empty, Key);
        Assert.Equal(KeyCheckStatus.Invalid, result.Check!.Status);
        Assert.Equal("supertext.keycheck.invalid", Messages.ForKeyCheck(result.Check).Key);
    }

    [Fact]
    public async Task A_failing_network_never_throws()
    {
        var http = new FakeHttp { Fail = true };
        var result = await VersionReports.RunAsync(ReporterAction.OnRequest, Context(http, enabled: true), ReporterState.Empty, Key);
        Assert.Equal(KeyCheckStatus.Unreachable, result.Check!.Status);
        Assert.False(result.Sent);
    }

    [Fact]
    public async Task Send_configuration_sends_packages_and_the_language_mapping()
    {
        var http = new FakeHttp();
        Extension[] packages = [new("Kentico.Xperience.Lucene", "15.0.0", true, "package")];
        PluginHealth.LanguageMapping[] languages = [new("en-US", "en-US"), new("de-CH", "de-CH"), new("en-IE", null)];

        var result = await VersionReports.SendConfigurationAsync(Context(http, enabled: true), ReporterState.Empty, packages, languages);

        Assert.True(result.Sent);
        var report = JsonNode.Parse(http.Reports.Single())!;
        Assert.Equal("extensions", report["event"]!.GetValue<string>());
        Assert.Equal("Kentico.Xperience.Lucene", report["extensions"]![0]!["name"]!.GetValue<string>());
        Assert.Equal("de-CH", report["languages"]![1]!["supertext"]!.GetValue<string>());
    }

    [Fact]
    public async Task Send_configuration_sends_nothing_with_reports_off()
    {
        var http = new FakeHttp();
        var result = await VersionReports.SendConfigurationAsync(Context(http, enabled: false), ReporterState.Empty, [new("a.b")], [new("de-CH", "de-CH")]);
        Assert.False(result.Sent);
        Assert.Empty(http.Requests);
    }

    [Theory]
    [InlineData("Kentico.Xperience.Lucene", true)]
    [InlineData("XperienceCommunity.Localization", true)]
    [InlineData("Acme.Xperience.Widgets", true)]
    [InlineData("Newtonsoft.Json", false)]
    [InlineData("CMS.Core", false)]
    public void Integrations_are_recognized_by_name(string name, bool expected)
        => Assert.Equal(expected, SupertextReporting.IsXperienceIntegration(name));

    [Fact]
    public void Plugin_Health_knows_the_dashboard()
        => Assert.StartsWith("https://", Reporting.DefaultReportUrl);

    private static ReportingContext Context(FakeHttp http, bool enabled)
        => new(enabled, "https://www.example.ch", "1.2.3", "31.11.0", FakeHttp.Api)
        {
            ReportUrl = FakeHttp.ReportUrl,
            HttpClient = new HttpClient(http),
        };
}
