using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Supertext.Kentico.Xperience.Translation.Core;
using Supertext.Kentico.Xperience.Translation.Services;

namespace Supertext.Kentico.Xperience.Translation.Controllers;

/// <summary>
/// <c>GET /supertext/ping?challenge=…</c>: public (no login, no session, no antiforgery token), so Supertext Plugin
/// Health can check that the installation is reachable. Answers only with Plugin Health's <c>PingResponse</c> (the
/// challenge echoed, nothing else) and only while version reports are on (404 otherwise).
/// </summary>
[AllowAnonymous]
[IgnoreAntiforgeryToken]
[ApiExplorerSettings(IgnoreApi = true)]
public sealed class PingController(SettingsStore store) : Controller
{
    [HttpGet("supertext/ping")]
    public IActionResult Ping(string challenge = null)
    {
        var answer = VersionReports.Ping(challenge, SupertextReporting.Enabled(store.Load()));
        foreach (var (name, value) in answer.Headers)
        {
            if (!string.Equals(name, "Content-Type", StringComparison.OrdinalIgnoreCase))
            {
                Response.Headers[name] = value;
            }
        }
        return new ContentResult
        {
            StatusCode = answer.Status,
            ContentType = answer.Headers.TryGetValue("Content-Type", out var type) ? type : "application/json",
            Content = answer.Body,
        };
    }
}
