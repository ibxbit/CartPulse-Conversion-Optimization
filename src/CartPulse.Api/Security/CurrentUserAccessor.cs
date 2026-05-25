using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using CartPulse.Shared.Enums;

namespace CartPulse.Api.Security;

/// <summary>
/// Snapshot of the authenticated principal for the current request.
/// Used by services that must enforce per-user data isolation
/// (e.g., notification scoping, report ownership checks).
/// </summary>
public sealed record CurrentUser(Guid UserId, string Username, UserRole Role)
{
    public bool IsAdmin => Role == UserRole.Admin;
}

public interface ICurrentUserAccessor
{
    /// <summary>
    /// Returns the authenticated user, or null when no authenticated principal
    /// is bound to the current request (e.g., background service, anonymous endpoint).
    /// </summary>
    CurrentUser? Get();

    /// <summary>
    /// Same as <see cref="Get"/> but throws when no authenticated principal is present.
    /// Services should use this when their entire surface assumes authentication.
    /// </summary>
    CurrentUser Require();
}

public sealed class CurrentUserAccessor : ICurrentUserAccessor
{
    private readonly IHttpContextAccessor _httpContextAccessor;

    public CurrentUserAccessor(IHttpContextAccessor httpContextAccessor)
    {
        _httpContextAccessor = httpContextAccessor;
    }

    public CurrentUser? Get()
    {
        var ctx = _httpContextAccessor.HttpContext;
        var principal = ctx?.User;
        if (principal?.Identity?.IsAuthenticated != true)
        {
            return null;
        }

        var idClaim = principal.FindFirst(JwtRegisteredClaimNames.Sub)?.Value
            ?? principal.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (!Guid.TryParse(idClaim, out var userId))
        {
            return null;
        }

        var username = principal.FindFirst(JwtRegisteredClaimNames.UniqueName)?.Value
            ?? principal.FindFirst(ClaimTypes.Name)?.Value
            ?? principal.Identity?.Name
            ?? string.Empty;

        var roleClaim = principal.FindFirst(ClaimTypes.Role)?.Value;
        if (!Enum.TryParse<UserRole>(roleClaim, ignoreCase: true, out var role))
        {
            role = UserRole.Analyst;
        }

        return new CurrentUser(userId, username, role);
    }

    public CurrentUser Require()
    {
        return Get() ?? throw new UnauthorizedAccessException(
            "An authenticated principal is required for this operation.");
    }
}
