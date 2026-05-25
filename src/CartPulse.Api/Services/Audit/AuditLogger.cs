using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using CartPulse.Api.Data;
using CartPulse.Api.Models;
using CartPulse.Shared.Enums;

namespace CartPulse.Api.Services.Audit;

public interface IAuditLogger
{
    Task LogAsync(
        string action,
        string resourceType,
        string? resourceId,
        AuditOutcome outcome,
        string? details = null,
        CancellationToken ct = default);

    Task LogAsync(
        HttpContext? httpContext,
        string action,
        string resourceType,
        string? resourceId,
        AuditOutcome outcome,
        string? details = null,
        CancellationToken ct = default);
}

public sealed class AuditLogger : IAuditLogger
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly ILogger<AuditLogger> _logger;

    public AuditLogger(
        IServiceScopeFactory scopeFactory,
        IHttpContextAccessor httpContextAccessor,
        ILogger<AuditLogger> logger)
    {
        _scopeFactory = scopeFactory;
        _httpContextAccessor = httpContextAccessor;
        _logger = logger;
    }

    public Task LogAsync(
        string action,
        string resourceType,
        string? resourceId,
        AuditOutcome outcome,
        string? details = null,
        CancellationToken ct = default)
    {
        return LogAsync(_httpContextAccessor.HttpContext, action, resourceType, resourceId, outcome, details, ct);
    }

    public async Task LogAsync(
        HttpContext? httpContext,
        string action,
        string resourceType,
        string? resourceId,
        AuditOutcome outcome,
        string? details = null,
        CancellationToken ct = default)
    {
        var (actorId, actorUsername) = ResolveActor(httpContext);

        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.AuditLogs.Add(new AuditLog
            {
                ActorUserId = actorId,
                ActorUsername = string.IsNullOrEmpty(actorUsername) ? "anonymous" : actorUsername!,
                Action = action,
                ResourceType = resourceType,
                ResourceId = resourceId,
                Outcome = outcome,
                AtUtc = DateTime.UtcNow,
                Details = details
            });
            await db.SaveChangesAsync(ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to write audit log for action {Action} on {ResourceType}.", action, resourceType);
        }
    }

    private static (Guid? id, string? username) ResolveActor(HttpContext? ctx)
    {
        if (ctx?.User?.Identity?.IsAuthenticated != true)
        {
            return (null, null);
        }

        Guid? id = null;
        var idClaim = ctx.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value
            ?? ctx.User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (Guid.TryParse(idClaim, out var parsedId))
        {
            id = parsedId;
        }

        var name = ctx.User.FindFirst(JwtRegisteredClaimNames.UniqueName)?.Value
            ?? ctx.User.FindFirst(ClaimTypes.Name)?.Value
            ?? ctx.User.Identity?.Name;

        return (id, name);
    }
}
