using CartPulse.Api.Authorization;
using CartPulse.Api.Data;
using CartPulse.Api.Util;
using CartPulse.Shared.Enums;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CartPulse.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[RequireRole(UserRole.Admin)]
public sealed class AuditController : ControllerBase
{
    private const int MaxPageSize = 500;
    private const int DefaultPageSize = 100;

    private readonly AppDbContext _db;
    private readonly ITimeFormatter _time;

    public AuditController(AppDbContext db, ITimeFormatter time)
    {
        _db = db;
        _time = time;
    }

    /// <summary>
    /// Lists audit entries.
    /// <para>
    /// Time-format contract:
    ///   <c>atUtc</c> — canonical storage timestamp, UTC ISO-8601. Use this for
    ///   parsing, sorting, and downstream processing.
    ///   <c>atDisplay12h</c> / <c>atDisplay12hFull</c> — PRESENTATION-ONLY 12-hour
    ///   server-local strings. Not safe to parse.
    ///   The legacy <c>atServerLocal</c> / <c>atServerLocalFull</c> aliases are
    ///   retained for backward compatibility and will be removed in a future release.
    /// </para>
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> Get(
        [FromQuery] DateTime? from,
        [FromQuery] DateTime? to,
        [FromQuery] string? user,
        [FromQuery] string? resource,
        [FromQuery] int? take,
        CancellationToken ct)
    {
        var pageSize = Math.Clamp(take ?? DefaultPageSize, 1, MaxPageSize);

        var query = _db.AuditLogs.AsNoTracking();

        if (from.HasValue)
        {
            var fromUtc = ToUtc(from.Value);
            query = query.Where(a => a.AtUtc >= fromUtc);
        }
        if (to.HasValue)
        {
            var toUtc = ToUtc(to.Value);
            query = query.Where(a => a.AtUtc <= toUtc);
        }
        if (!string.IsNullOrWhiteSpace(user))
        {
            query = query.Where(a => a.ActorUsername == user);
        }
        if (!string.IsNullOrWhiteSpace(resource))
        {
            query = query.Where(a => a.ResourceType == resource);
        }

        var rows = await query
            .OrderByDescending(a => a.AtUtc)
            .Take(pageSize)
            .ToListAsync(ct);

        var response = rows.Select(a => new
        {
            id = a.Id,
            actorUserId = a.ActorUserId,
            actorUsername = a.ActorUsername,
            action = a.Action,
            resourceType = a.ResourceType,
            resourceId = a.ResourceId,
            outcome = a.Outcome.ToString(),
            // Canonical storage timestamp — always UTC ISO-8601.
            atUtc = a.AtUtc,
            // Presentation-only fields (12-hour server-local). New name is preferred.
            atDisplay12h = _time.Format12Hour(a.AtUtc),
            atDisplay12hFull = _time.FormatDateAnd12Hour(a.AtUtc),
            // Deprecated aliases — kept until clients are migrated.
            atServerLocal = _time.Format12Hour(a.AtUtc),
            atServerLocalFull = _time.FormatDateAnd12Hour(a.AtUtc),
            timezone = _time.TimezoneId,
            details = a.Details
        });

        return Ok(new
        {
            count = rows.Count,
            pageSize,
            timezone = _time.TimezoneId,
            // Make the storage vs presentation contract explicit on every response.
            storageFormat = TimeFormatter.CanonicalStorageFormat,
            displayFormat = TimeFormatter.PresentationFormatLabel,
            timeFormat = _time.TimeFormat,
            items = response
        });
    }

    private static DateTime ToUtc(DateTime input) => input.Kind switch
    {
        DateTimeKind.Utc => input,
        DateTimeKind.Local => input.ToUniversalTime(),
        _ => DateTime.SpecifyKind(input, DateTimeKind.Utc)
    };
}
