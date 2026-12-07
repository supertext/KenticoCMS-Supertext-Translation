using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Supertext.Kentico.Xperience.Translation.Core;
using Supertext.Kentico.Xperience.Translation.Reviews;

namespace Supertext.Kentico.Xperience.Translation.Controllers;

/// <summary>
/// <c>POST /supertext/reviews/webhook</c>: Supertext calls it when a reviewed translation is delivered or failed.
/// Public (no login, no antiforgery token), but every call must carry a valid Standard Webhooks signature made with
/// the secret stored at registration (400 otherwise, 404 when no webhook is registered). Nothing from the call itself
/// is written: the order's status and file are fetched from Supertext, as with <b>Update status</b>.
/// </summary>
[AllowAnonymous]
[IgnoreAntiforgeryToken]
[ApiExplorerSettings(IgnoreApi = true)]
public sealed class ReviewWebhookController(ReviewService reviews) : Controller
{
    /// <summary>Webhook bodies are small JSON events.</summary>
    private const int MaxBodyBytes = 64 * 1024;

    [HttpPost(ReviewLogic.WebhookPath)]
    [RequestSizeLimit(MaxBodyBytes)]
    public async Task<IActionResult> Receive(CancellationToken cancellationToken)
    {
        string body;
        using (var reader = new StreamReader(Request.Body, System.Text.Encoding.UTF8))
        {
            body = await reader.ReadToEndAsync(cancellationToken);
        }
        var headers = Request.Headers
            .Where(h => h.Key.StartsWith("webhook-", StringComparison.OrdinalIgnoreCase))
            .Select(h => new KeyValuePair<string, string>(h.Key.ToLowerInvariant(), h.Value.ToString()))
            .ToList();
        var status = await reviews.HandleWebhookAsync(headers, body, cancellationToken);
        return StatusCode(status);
    }
}
