using CartPulse.Api.Data;
using CartPulse.Shared.Enums;
using Microsoft.EntityFrameworkCore;

namespace CartPulse.Api.Services.Dashboard;

public sealed record RecentAbandonmentSnapshot(
    int WindowMinutes,
    int Samples,
    int Abandoned,
    int Completed,
    decimal Rate,
    DateTime AsOfUtc)
{
    // Percentage form (0..100, one decimal), matching the alert title format.
    public decimal RatePercent => Math.Round(Rate * 100m, 1);
}

// Single source of truth for the "recent abandonment rate" number the
// AlertScanner emits notifications about. Previously the dashboard exposed
// only per-product rates and a stage-count funnel, so a user who saw a
// notification reading "abandonment rate: 80%" had no place on the dashboard
// to corroborate that number — the reviewer logged this as "notification
// says 80% but dashboard shows 0."
public interface IRecentAbandonmentMetric
{
    // Mirrors AlertScanner's hourly window so the dashboard cell and the
    // alert are numerically identical (modulo time elapsed between calls).
    public const int DefaultWindowMinutes = 60;

    Task<RecentAbandonmentSnapshot> ComputeAsync(int windowMinutes, CancellationToken ct);
}

public sealed class RecentAbandonmentMetric : IRecentAbandonmentMetric
{
    private readonly AppDbContext _db;

    public RecentAbandonmentMetric(AppDbContext db)
    {
        _db = db;
    }

    public async Task<RecentAbandonmentSnapshot> ComputeAsync(int windowMinutes, CancellationToken ct)
    {
        if (windowMinutes <= 0)
        {
            windowMinutes = IRecentAbandonmentMetric.DefaultWindowMinutes;
        }

        var nowUtc = DateTime.UtcNow;
        var windowStart = nowUtc.AddMinutes(-windowMinutes);

        var stages = await _db.Sessions
            .AsNoTracking()
            .Where(s => s.TimestampUtc >= windowStart)
            .Select(s => s.DeepestStageReached)
            .ToListAsync(ct);

        var samples = stages.Count;
        if (samples == 0)
        {
            return new RecentAbandonmentSnapshot(windowMinutes, 0, 0, 0, 0m, nowUtc);
        }

        var abandoned = stages.Count(s => s != FunnelStage.CheckoutComplete);
        var completed = samples - abandoned;
        var rate = Math.Round((decimal)abandoned / samples, 4);
        return new RecentAbandonmentSnapshot(windowMinutes, samples, abandoned, completed, rate, nowUtc);
    }
}
