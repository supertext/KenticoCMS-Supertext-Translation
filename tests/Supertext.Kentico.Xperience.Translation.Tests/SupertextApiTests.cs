using System.Net;
using Supertext.Kentico.Xperience.Translation.Core;
using Supertext.Kentico.Xperience.Translation.Sdk.V1;
using Xunit;

namespace Supertext.Kentico.Xperience.Translation.Tests;

/// <summary>The package's use of the SDK's API v2 client (fake HTTP).</summary>
public class SupertextApiTests
{
    [Theory]
    [InlineData(" st_live_abc ", "st_live_abc")]
    [InlineData("Bearer st_live_abc", "st_live_abc")]
    [InlineData("bearer  st_live_abc", "st_live_abc")]
    [InlineData(null, "")]
    public void Api_key_as_pasted(string pasted, string expected)
        => Assert.Equal(expected, SupertextApi.NormalizeApiKey(pasted));

    [Theory]
    [InlineData("https://staging.example.ch/v1/", "https://staging.example.ch/v1/")]
    [InlineData("http://localhost:4010/v1/", "http://localhost:4010/v1/")]
    [InlineData("http://127.0.0.1:4010/v1/", "http://127.0.0.1:4010/v1/")]
    [InlineData("http://evil.example.ch/v1/", "")]
    [InlineData("not a url", "")]
    [InlineData(null, "")]
    public void Endpoint_only_https_or_local_http(string endpoint, string expected)
        => Assert.Equal(expected, SupertextApi.NormalizeEndpoint(endpoint));

    [Fact]
    public async Task Translates_plain_and_html_segments_with_the_bearer_key()
    {
        var http = new FakeHttp();
        var client = SupertextApi.CreateClient(new SupertextConnection("Bearer st_live_test", FakeHttp.Api), new HttpClient(http));
        KeyValuePair<string, Segment>[] segments =
        [
            new(TranslatableFields.DisplayNameKey, new Segment("Home")),
            new("Title", new Segment("Hello")),
            new("Body", new Segment("<p>Our <b>new</b> shop</p>", true)),
            new("Blank", new Segment("  ")),
        ];

        var result = await SupertextApi.TranslateAsync(client, segments, "en", "de-CH", "more");

        Assert.Equal("[de-CH] Home", result[TranslatableFields.DisplayNameKey]);
        Assert.Equal("[de-CH] Hello", result["Title"]);
        Assert.Equal("[de-CH] <p>Our <b>new</b> shop</p>", result["Body"]);
        Assert.Equal("  ", result["Blank"]);
        Assert.All(http.Authorizations, a => Assert.Equal("Bearer st_live_test", a));
        Assert.Equal(2, http.TranslateBodies.Count);
        Assert.Contains(http.TranslateBodies, b => b["tag_handling"]?.GetValue<string>() == "html");
        Assert.All(http.TranslateBodies, b => Assert.Equal("en", b["source_lang"]!.GetValue<string>()));
        Assert.All(http.TranslateBodies, b => Assert.Equal("more", b["politeness"]!.GetValue<string>()));
    }

    [Fact]
    public async Task No_politeness_for_targets_without_it()
    {
        var http = new FakeHttp();
        var client = SupertextApi.CreateClient(new SupertextConnection("st_live_test", FakeHttp.Api), new HttpClient(http));
        await SupertextApi.TranslateAsync(client, [new("Title", new Segment("Hallo"))], "de", "en-US", "more");
        Assert.Null(http.TranslateBodies.Single()["politeness"]);
    }

    [Fact]
    public async Task Nothing_to_translate_sends_nothing()
    {
        var http = new FakeHttp();
        var client = SupertextApi.CreateClient(new SupertextConnection("st_live_test", FakeHttp.Api), new HttpClient(http));
        Assert.Empty(await SupertextApi.TranslateAsync(client, [], "en", "de-DE", "default"));
        Assert.Empty(http.Requests);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "authentication_failure", "supertext.error.authentication")]
    [InlineData(HttpStatusCode.PaymentRequired, "insufficient_credit", "supertext.error.insufficientcredit")]
    [InlineData(HttpStatusCode.UnprocessableEntity, "invalid_request", "supertext.error.invalidrequest")]
    [InlineData(HttpStatusCode.ServiceUnavailable, "service_unavailable", "supertext.error.unreachable")]
    public async Task Errors_become_messages(HttpStatusCode status, string code, string key)
    {
        var http = new FakeHttp { TranslateStatus = status };
        var client = SupertextApi.CreateClient(new SupertextConnection("st_live_test", FakeHttp.Api), new HttpClient(http));
        var error = await Assert.ThrowsAnyAsync<Exception>(() => SupertextApi.TranslateAsync(client, [new("Title", new Segment("Hello"))], "en", "de-DE", "default"));
        Assert.Equal(code, SupertextApi.ErrorCode(error));
        Assert.Equal(key, Messages.ForError(error, "Deutsch").Key);
    }

    [Fact]
    public async Task Missing_key_sends_nothing()
    {
        var http = new FakeHttp();
        var client = SupertextApi.CreateClient(new SupertextConnection("", FakeHttp.Api), new HttpClient(http));
        var error = await Assert.ThrowsAnyAsync<Exception>(() => SupertextApi.TranslateAsync(client, [new("Title", new Segment("Hello"))], "en", "de-DE", "default"));
        Assert.Equal("missing_api_key", SupertextApi.ErrorCode(error));
        Assert.Equal(new object[] { SupertextApi.ApiKeyUrl, SupertextApi.SignupUrl }, Messages.ForError(error, "Deutsch").Args);
        Assert.Empty(http.Requests);
    }

    [Fact]
    public void Unmapped_language_names_the_language()
    {
        var error = Assert.Throws<SupertextException>(() => LanguageMapping.Target(new ContentLanguage("ie", "en-IE", "English (Ireland)"), new Dictionary<string, string>()));
        var message = Messages.ForError(error, "English (Ireland)");
        Assert.Equal("supertext.error.unsupportedlanguage", message.Key);
        Assert.Equal(["English (Ireland)"], message.Args);
    }

    [Fact]
    public void Unknown_exceptions_are_unexpected()
        => Assert.Equal("supertext.error.unexpected", Messages.ForError(new InvalidOperationException("x"), "Deutsch").Key);

    [Fact]
    public void Links_become_plain_text_for_notifications()
        => Assert.Equal(
            "Create one at supertext.com (https://www.supertext.com/person/en/account/signin) & go.",
            PlainText.FromHtml("Create one at <a href=\"https://www.supertext.com/person/en/account/signin\" target=\"_blank\" rel=\"noopener\">supertext.com</a> &amp; go."));
}
