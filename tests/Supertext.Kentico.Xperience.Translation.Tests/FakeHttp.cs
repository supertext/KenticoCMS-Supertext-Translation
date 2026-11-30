using System.Net;
using System.Text;
using System.Text.Json.Nodes;

namespace Supertext.Kentico.Xperience.Translation.Tests;

/// <summary>
/// Stands in for Supertext's API v2 and Plugin Health: <c>GET account</c>, <c>POST translate/ai/text</c> (answers
/// "[target] text" per input) and the report endpoint. Never the live API.
/// </summary>
internal sealed class FakeHttp : HttpMessageHandler
{
    public const string Api = "https://api.test/v1/";
    public const string ReportUrl = "https://health.test/api/v1/report";

    public HttpStatusCode AccountStatus { get; init; } = HttpStatusCode.OK;

    public HttpStatusCode TranslateStatus { get; init; } = HttpStatusCode.OK;

    public bool Fail { get; init; }

    public List<string> Requests { get; } = [];

    public List<string> Authorizations { get; } = [];

    public List<JsonNode> TranslateBodies { get; } = [];

    public List<string> Reports { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        Requests.Add(request.Method + " " + request.RequestUri);
        Authorizations.Add(request.Headers.Authorization?.ToString());
        if (Fail)
        {
            throw new HttpRequestException("connection refused");
        }
        var url = request.RequestUri!.ToString();
        if (url == ReportUrl)
        {
            Reports.Add(await request.Content!.ReadAsStringAsync(ct));
            return Json(HttpStatusCode.Accepted, "{\"ok\":true}");
        }
        if (url == Api + "account")
        {
            return AccountStatus == HttpStatusCode.OK
                ? Json(HttpStatusCode.OK, "{\"workspace_id\":\"w1\",\"workspace_name\":\"Test\",\"api_key_name\":\"k\",\"api_key_prefix\":\"st_live_ab\",\"api_key_expires_at\":\"2027-01-01T00:00:00Z\"}")
                : Problem(AccountStatus);
        }
        if (url == Api + "translate/ai/text")
        {
            if (TranslateStatus != HttpStatusCode.OK)
            {
                return Problem(TranslateStatus);
            }
            var body = JsonNode.Parse(await request.Content!.ReadAsStringAsync(ct))!;
            TranslateBodies.Add(body);
            var target = body["target_lang"]!.GetValue<string>();
            var texts = body["text"]!.AsArray().Select(t => $"[{target}] {t!.GetValue<string>()}");
            return Json(HttpStatusCode.OK, new JsonObject { ["translated_text"] = new JsonArray(texts.Select(t => (JsonNode)JsonValue.Create(t)).ToArray()) }.ToJsonString());
        }
        return Problem(HttpStatusCode.NotFound);
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string body)
        => new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private static HttpResponseMessage Problem(HttpStatusCode status)
        => new(status) { Content = new StringContent($"{{\"title\":\"Error\",\"status\":{(int)status},\"code\":\"TEST_ERROR\",\"detail\":\"Test detail\"}}", Encoding.UTF8, "application/problem+json") };
}
