using Supertext.Kentico.Xperience.Translation.PluginHealth;

namespace Supertext.Kentico.Xperience.Translation.Core;

/// <summary>A UI text: a resource key (<c>SupertextResources.resx</c>) and its arguments.</summary>
public sealed record Message(string Key, params object[] Args);

/// <summary>
/// Which UI text explains an error or a key check result. The texts themselves are in
/// <c>SupertextResources*.resx</c> (English, German, French, Italian). No Xperience dependency (unit-tested).
/// </summary>
public static class Messages
{
    /// <summary>The message for a failed translation, by the SDK's error code. Supertext's own detail is appended untranslated where it helps.</summary>
    /// <param name="error">What was thrown.</param>
    /// <param name="language">The target language's display name.</param>
    public static Message ForError(Exception error, string language)
    {
        var code = SupertextApi.ErrorCode(error);
        return code switch
        {
            "missing_api_key" => new("supertext.error.missingapikey", SupertextApi.ApiKeyUrl, SupertextApi.SignupUrl),
            "authentication_failure" => new("supertext.error.authentication", SupertextApi.ApiKeyUrl, SupertextApi.SignupUrl),
            "insufficient_credit" => new("supertext.error.insufficientcredit"),
            "unsupported_language" => new("supertext.error.unsupportedlanguage", language),
            "invalid_request" => new("supertext.error.invalidrequest", DetailOrCode(error)),
            "too_many_requests" => new("supertext.error.toomanyrequests"),
            "service_unavailable" or "transport_error" or "timeout" => new("supertext.error.unreachable"),
            "payload_too_large" => new("supertext.error.toolarge"),
            null => new("supertext.error.unexpected", error.GetType().Name),
            _ => new("supertext.error.other", DetailOrCode(error)),
        };
    }

    /// <summary>The message for an API key check result (Plugin Health's key check, statuses ok/invalid/missing/unreachable/error).</summary>
    public static Message ForKeyCheck(KeyCheck check) => check?.Status switch
    {
        null => new("supertext.keycheck.none"),
        KeyCheckStatus.Ok => new("supertext.keycheck.ok"),
        KeyCheckStatus.Invalid => new("supertext.keycheck.invalid", SupertextApi.ApiKeyUrl, SupertextApi.SignupUrl),
        KeyCheckStatus.Missing => new("supertext.keycheck.missing", SupertextApi.ApiKeyUrl, SupertextApi.SignupUrl),
        KeyCheckStatus.Unreachable => new("supertext.keycheck.unreachable"),
        _ => new("supertext.keycheck.error", check.HttpStatus?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? check.ErrorCode ?? "?"),
    };

    private static string DetailOrCode(Exception error)
    {
        var detail = SupertextApi.Detail(error);
        if (!string.IsNullOrWhiteSpace(detail))
        {
            return detail.Length <= 200 ? detail : detail[..200];
        }
        var status = SupertextApi.HttpStatus(error);
        return status is null ? SupertextApi.ErrorCode(error) : $"HTTP {status}";
    }
}

/// <summary>Turns a UI text with links into plain text for notifications that can't show HTML.</summary>
public static partial class PlainText
{
    /// <summary><c>&lt;a href="URL" …&gt;text&lt;/a&gt;</c> → <c>text (URL)</c>; other tags removed; entities decoded.</summary>
    public static string FromHtml(string html)
    {
        if (string.IsNullOrEmpty(html))
        {
            return html ?? string.Empty;
        }
        var text = LinkPattern().Replace(html, m => $"{m.Groups["text"].Value} ({m.Groups["url"].Value})");
        text = TagPattern().Replace(text, string.Empty);
        return System.Net.WebUtility.HtmlDecode(text);
    }

    [System.Text.RegularExpressions.GeneratedRegex("<a\\s[^>]*href=\"(?<url>[^\"]*)\"[^>]*>(?<text>[^<]*)</a>", System.Text.RegularExpressions.RegexOptions.IgnoreCase)]
    private static partial System.Text.RegularExpressions.Regex LinkPattern();

    [System.Text.RegularExpressions.GeneratedRegex("<[^>]+>")]
    private static partial System.Text.RegularExpressions.Regex TagPattern();
}
