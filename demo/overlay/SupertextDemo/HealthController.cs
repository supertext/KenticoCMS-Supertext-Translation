using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace SupertextDemo;

/// <summary><c>GET /health</c> for Railway's health check: 200 once the application runs.</summary>
[AllowAnonymous]
public sealed class HealthController : Controller
{
    [HttpGet("health")]
    public IActionResult Health() => Content("ok", "text/plain");
}
