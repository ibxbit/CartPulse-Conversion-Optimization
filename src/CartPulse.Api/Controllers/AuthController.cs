using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using CartPulse.Api.Services.Auth;
using CartPulse.Shared.Dtos.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CartPulse.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public sealed class AuthController : ControllerBase
{
    private readonly IAuthService _auth;

    public AuthController(IAuthService auth)
    {
        _auth = auth;
    }

    [HttpPost("login")]
    [AllowAnonymous]
    public async Task<IActionResult> Login([FromBody] LoginRequest request, CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            return BadRequest(ModelState);
        }

        var ip = HttpContext.Connection.RemoteIpAddress?.ToString();
        var result = await _auth.LoginAsync(request, ip, ct);

        return result.Status switch
        {
            AuthStatus.Success => Ok(result.Response),
            AuthStatus.Locked => StatusCode(StatusCodes.Status423Locked, new
            {
                error = "account_locked",
                remainingSeconds = result.RemainingLockSeconds
            }),
            AuthStatus.Inactive => Unauthorized(new { error = "account_inactive" }),
            _ => Unauthorized(new { error = "invalid_credentials" })
        };
    }

    [HttpPost("logout")]
    [Authorize]
    public async Task<IActionResult> Logout(CancellationToken ct)
    {
        var jti = User.FindFirst(JwtRegisteredClaimNames.Jti)?.Value;
        var expClaim = User.FindFirst(JwtRegisteredClaimNames.Exp)?.Value;

        var expiresUtc = DateTime.UtcNow.AddMinutes(60);
        if (long.TryParse(expClaim, out var expUnix))
        {
            expiresUtc = DateTimeOffset.FromUnixTimeSeconds(expUnix).UtcDateTime;
        }

        if (!string.IsNullOrEmpty(jti))
        {
            await _auth.LogoutAsync(jti, expiresUtc, ct);
        }

        return NoContent();
    }
}
