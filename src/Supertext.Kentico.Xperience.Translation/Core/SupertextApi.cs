using Supertext.Kentico.Xperience.Translation.Sdk.V1;
using V2 = Supertext.Kentico.Xperience.Translation.Sdk.V2;

namespace Supertext.Kentico.Xperience.Translation.Core;

/// <summary>Where to send translations and with which key (settings combined with the environment).</summary>
/// <param name="ApiKey">The API v2 workspace key (<c>st_live_…</c>), without <c>Bearer </c>; empty if none is set.</param>
/// <param name="Endpoint">The API base URL; empty = Supertext's live API v2.</param>
public sealed record SupertextConnection(string ApiKey, string Endpoint);

/// <summary>
/// The package's use of the Supertext SDK: Supertext's API v2 (the platform API, <c>Sdk.V2.SupertextClient</c>).
/// Texts go as keyed segments to <c>TranslateTextsAsync</c> (plain text in <c>translate/ai/text</c> requests,
/// rich text with <c>tag_handling: html</c>, a single very long segment through the file endpoint).
/// No Xperience dependency (unit-tested against a fake HTTP handler).
/// </summary>
public static class SupertextApi
{
    /// <summary>Create a Supertext account (or log in).</summary>
    public const string SignupUrl = "https://www.supertext.com/person/en/account/signin";

    /// <summary>Generate the AI API key (supertext.com → Integrations → API; requires the Admin role).</summary>
    public const string ApiKeyUrl = "https://www.supertext.com/en/integrations/api";

    /// <summary>Sent with every request, after the SDK's own user agent.</summary>
    public static string UserAgent => "Supertext.Kentico.Xperience.Translation/" + PackageVersion.Current;

    /// <summary>A key as pasted (with or without <c>Bearer </c>, surrounding blanks) → the bare key; empty for none.</summary>
    public static string NormalizeApiKey(string apiKey)
    {
        var key = (apiKey ?? string.Empty).Trim();
        if (key.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            key = key[7..].Trim();
        }
        return key;
    }

    /// <summary>
    /// An endpoint override (stand-in, staging) or empty for the live API. Only https URLs, or http for
    /// localhost (the stand-in in tests); anything else is ignored, so a typo never sends the key in clear text.
    /// </summary>
    public static string NormalizeEndpoint(string endpoint)
    {
        var value = (endpoint ?? string.Empty).Trim();
        if (value.Length == 0 || !Uri.TryCreate(value, UriKind.Absolute, out var uri))
        {
            return string.Empty;
        }
        var local = uri.IsLoopback || uri.Host == "localhost" || uri.Host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase);
        return uri.Scheme == Uri.UriSchemeHttps || (uri.Scheme == Uri.UriSchemeHttp && local) ? value : string.Empty;
    }

    /// <summary>A client for one translation or key check.</summary>
    public static V2.SupertextClient CreateClient(SupertextConnection connection, HttpClient httpClient = null, TimeProvider timeProvider = null)
        => new(NormalizeApiKey(connection?.ApiKey), Options(connection?.Endpoint, httpClient, timeProvider));

    /// <summary>The SDK options for an endpoint (empty = live API v2).</summary>
    public static V2.SupertextClientOptions Options(string endpoint, HttpClient httpClient = null, TimeProvider timeProvider = null)
    {
        var baseUrl = NormalizeEndpoint(endpoint);
        return new V2.SupertextClientOptions
        {
            BaseUrl = baseUrl.Length > 0 ? baseUrl : V2.SupertextClient.LiveBaseUrl,
            UserAgent = UserAgent,
            HttpClient = httpClient,
            TimeProvider = timeProvider,
            Timeout = TimeSpan.FromSeconds(300),
        };
    }

    /// <summary>
    /// Translates one item's segments into one language. Returns the translations by key (blank segments come
    /// back unchanged). Throws the SDK's <see cref="V2.SupertextException"/> (or <see cref="SupertextException"/>
    /// for an unmapped language) with a stable code: see <see cref="ErrorCode"/>.
    /// </summary>
    public static async Task<IReadOnlyDictionary<string, string>> TranslateAsync(
        V2.SupertextClient client,
        IReadOnlyList<KeyValuePair<string, Segment>> segments,
        string sourceCode,
        string targetCode,
        string politeness,
        CancellationToken cancellationToken = default)
    {
        if (segments.Count == 0)
        {
            return new Dictionary<string, string>();
        }
        return await client.TranslateTextsAsync(
            segments,
            targetCode,
            string.IsNullOrWhiteSpace(sourceCode) ? null : sourceCode,
            LanguageMapping.PolitenessFor(targetCode, politeness),
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The SDK's error code of an exception (<c>missing_api_key</c>, <c>authentication_failure</c>, …), or null for any other exception.</summary>
    public static string ErrorCode(Exception error) => error switch
    {
        V2.SupertextException e => e.Code,
        SupertextException e => e.Code,
        _ => null,
    };

    /// <summary>The HTTP status of an SDK error, if Supertext answered.</summary>
    public static int? HttpStatus(Exception error) => error switch
    {
        V2.SupertextException e => e.Status,
        SupertextException e => e.Status,
        _ => null,
    };

    /// <summary>Supertext's own explanation (at most 200 characters, untranslated), if any.</summary>
    public static string Detail(Exception error) => error switch
    {
        V2.SupertextException e => e.Detail,
        SupertextException e => e.Detail,
        _ => null,
    };
}
