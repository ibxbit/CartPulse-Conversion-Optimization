using CartPulse.Api.Data;
using CartPulse.Shared.Dtos.Sessions;
using Microsoft.EntityFrameworkCore;

namespace CartPulse.Api.Services.Sessions;

public interface ISessionService
{
    Task<List<SessionListItem>> ListAsync(
        string? visitorId,
        DateTime? fromUtc,
        DateTime? toUtc,
        int? take,
        int? skip,
        CancellationToken ct);

    Task<SessionResponse?> GetAsync(Guid id, CancellationToken ct);
}

public sealed class SessionService : ISessionService
{
    private const int DefaultPageSize = 100;
    private const int MaxPageSize = 500;

    private readonly AppDbContext _db;

    public SessionService(AppDbContext db)
    {
        _db = db;
    }

    public async Task<List<SessionListItem>> ListAsync(
        string? visitorId,
        DateTime? fromUtc,
        DateTime? toUtc,
        int? take,
        int? skip,
        CancellationToken ct)
    {
        var query = _db.Sessions.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(visitorId))
        {
            query = query.Where(s => s.VisitorId == visitorId);
        }
        if (fromUtc.HasValue)
        {
            var f = ToUtc(fromUtc.Value);
            query = query.Where(s => s.TimestampUtc >= f);
        }
        if (toUtc.HasValue)
        {
            var t = ToUtc(toUtc.Value);
            query = query.Where(s => s.TimestampUtc <= t);
        }

        var pageSize = Math.Clamp(take ?? DefaultPageSize, 1, MaxPageSize);
        var offset = Math.Max(0, skip ?? 0);

        return await query
            .OrderByDescending(s => s.TimestampUtc)
            .Skip(offset)
            .Take(pageSize)
            .Select(s => new SessionListItem
            {
                Id = s.Id,
                VisitorId = s.VisitorId,
                TimestampUtc = s.TimestampUtc,
                CartAdditions = s.CartAdditions,
                CartRemovals = s.CartRemovals,
                TotalDwellSeconds = s.TotalDwellSeconds,
                ExitPage = s.ExitPage,
                DeepestStageReached = s.DeepestStageReached
            })
            .ToListAsync(ct);
    }

    public async Task<SessionResponse?> GetAsync(Guid id, CancellationToken ct)
    {
        var session = await _db.Sessions
            .AsNoTracking()
            .Include(s => s.PageViews)
            .FirstOrDefaultAsync(s => s.Id == id, ct);

        if (session is null) return null;

        return new SessionResponse
        {
            Id = session.Id,
            VisitorId = session.VisitorId,
            TimestampUtc = session.TimestampUtc,
            CartAdditions = session.CartAdditions,
            CartRemovals = session.CartRemovals,
            CartValueUsd = session.CartValueUsd,
            TotalDwellSeconds = session.TotalDwellSeconds,
            ExitPage = session.ExitPage,
            DeepestStageReached = session.DeepestStageReached,
            BehavioralFingerprint = session.BehavioralFingerprint,
            CreatedAtUtc = session.CreatedAtUtc,
            PageViews = session.PageViews
                .OrderBy(pv => pv.SequenceNumber)
                .Select(pv => new SessionPageViewResponse
                {
                    PageUrl = pv.PageUrl,
                    SequenceNumber = pv.SequenceNumber,
                    DwellSeconds = pv.DwellSeconds,
                    EnteredAtUtc = pv.EnteredAtUtc
                })
                .ToList()
        };
    }

    private static DateTime ToUtc(DateTime input) => input.Kind switch
    {
        DateTimeKind.Utc => input,
        DateTimeKind.Local => input.ToUniversalTime(),
        _ => DateTime.SpecifyKind(input, DateTimeKind.Utc)
    };
}
