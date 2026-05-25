using System.ComponentModel.DataAnnotations;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using CartPulse.Api.Authorization;
using CartPulse.Api.Services.Audit;
using CartPulse.Api.Services.Confirmation;
using CartPulse.Shared.Enums;
using Microsoft.AspNetCore.Mvc;

namespace CartPulse.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[RequireRole(UserRole.Admin)]
public sealed class ConfirmationsController : ControllerBase
{
    private readonly IConfirmationTokenService _service;
    private readonly IAuditLogger _audit;

    public ConfirmationsController(IConfirmationTokenService service, IAuditLogger audit)
    {
        _service = service;
        _audit = audit;
    }

    public sealed class IssueRequest
    {
        [Required, MinLength(3), MaxLength(128)]
        public string ActionSignature { get; set; } = string.Empty;
    }

    [HttpPost]
    public IActionResult Issue([FromBody] IssueRequest request)
    {
        if (!ModelState.IsValid)
        {
            return BadRequest(ModelState);
        }

        if (!TryGetUserId(out var userId))
        {
            return Unauthorized(new { error = "unauthenticated" });
        }

        var issued = _service.Issue(userId, request.ActionSignature);
        return Ok(new
        {
            confirmationToken = issued.Token,
            actionSignature = issued.ActionSignature,
            expiresUtc = issued.ExpiresUtc,
            lifetimeSeconds = _service.LifetimeSeconds,
            header = RequiresConfirmationAttribute.ConfirmationHeader
        });
    }

    [HttpDelete("{token}")]
    public async Task<IActionResult> Cancel(string token, CancellationToken ct)
    {
        var result = _service.Cancel(token);

        await _audit.LogAsync(
            HttpContext,
            "DELETE /api/confirmations",
            "Confirmation",
            resourceId: result.ActionSignature,
            outcome: AuditOutcome.Cancelled,
            details: result.Cancelled ? "token_cancelled" : "token_unknown_or_expired",
            ct: ct);

        if (!result.Cancelled)
        {
            return NotFound(new { error = "token_unknown_or_expired" });
        }

        return Ok(new
        {
            cancelled = true,
            actionSignature = result.ActionSignature
        });
    }

    private bool TryGetUserId(out Guid userId)
    {
        var claim = User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value
            ?? User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        return Guid.TryParse(claim, out userId);
    }
}
