using System.Globalization;
using CartPulse.Api.Data;
using CartPulse.Api.Services.Notifications;
using CartPulse.Api.Util;
using CartPulse.Shared.Dtos.Dashboard;
using CartPulse.Shared.Enums;
using Microsoft.EntityFrameworkCore;

namespace CartPulse.Api.Services.Dashboard;

public interface IDashboardQueryService
{
    // Top-Abandoned dashboard contract: exactly the top 10 products.
    // The cap is enforced server-side regardless of any client-supplied
    // `limit` query value, so the endpoint cannot leak / page through
    // the full product catalog.
    public const int DefaultTopAbandonedLimit = 10;
    public const int MaxTopAbandonedLimit = 10;

    Task<List<TopAbandonedItem>> GetTopAbandonedAsync(int? limit, CancellationToken ct);
    Task<HeatmapResponse> GetHeatmapAsync(DateTime localDate, CancellationToken ct);
    Task<FunnelResponse> GetFunnelAsync(DateTime? fromUtc, DateTime? toUtc, CancellationToken ct);
    Task<RecentAbandonmentResponse> GetRecentAbandonmentAsync(int? windowMinutes, CancellationToken ct);
}

public sealed class DashboardQueryService : IDashboardQueryService
{
    private static readonly FunnelStage[] AllStages =
    {
        FunnelStage.Browse,
        FunnelStage.ProductView,
        FunnelStage.AddToCart,
        FunnelStage.Checkout,
        FunnelStage.CheckoutComplete
    };

    private readonly AppDbContext _db;
    private readonly ITimeFormatter _time;
    private readonly IRecentAbandonmentMetric _recent;

    public DashboardQueryService(
        AppDbContext db,
        ITimeFormatter time,
        IRecentAbandonmentMetric recent)
    {
        _db = db;
        _time = time;
        _recent = recent;
    }

    public async Task<RecentAbandonmentResponse> GetRecentAbandonmentAsync(int? windowMinutes, CancellationToken ct)
    {
        var window = windowMinutes is > 0
            ? windowMinutes.Value
            : IRecentAbandonmentMetric.DefaultWindowMinutes;
        var snapshot = await _recent.ComputeAsync(window, ct);
        return new RecentAbandonmentResponse
        {
            WindowMinutes = snapshot.WindowMinutes,
            Samples = snapshot.Samples,
            Abandoned = snapshot.Abandoned,
            Completed = snapshot.Completed,
            Rate = snapshot.Rate,
            RatePercent = snapshot.RatePercent,
            AsOfUtc = snapshot.AsOfUtc,
            AlertThresholdPercent = Math.Round(IAlertScanner.AbandonmentSpikeThreshold * 100m, 1),
            AlertMinSamples = IAlertScanner.AbandonmentSpikeMinSamples
        };
    }

    public async Task<List<TopAbandonedItem>> GetTopAbandonedAsync(int? limit, CancellationToken ct)
    {
        // Hard server-side cap: whatever the client sends (1, 50, 9999, even
        // negative), the response cannot exceed 10 rows. Default is 10 too.
        var requested = limit ?? IDashboardQueryService.DefaultTopAbandonedLimit;
        var capped = Math.Clamp(
            requested,
            1,
            IDashboardQueryService.MaxTopAbandonedLimit);

        // SQLite cannot ORDER BY decimal server-side. On SQLite we materialize
        // first; on SQL Server the original push-down ORDER BY runs unchanged.
        if (_db.IsSqlite())
        {
            var all = await _db.Products.AsNoTracking().ToListAsync(ct);
            return all
                .OrderByDescending(p => p.AbandonmentRate)
                .ThenBy(p => p.Sku)
                .Take(capped)
                .Select(p => new TopAbandonedItem
                {
                    ProductId = p.Id,
                    Sku = p.Sku,
                    Name = p.Name,
                    Category = p.Category,
                    PriceUsd = p.PriceUsd,
                    AbandonmentRate = p.AbandonmentRate
                })
                .ToList();
        }

        return await _db.Products
            .AsNoTracking()
            .OrderByDescending(p => p.AbandonmentRate)
            .ThenBy(p => p.Sku)
            .Take(capped)
            .Select(p => new TopAbandonedItem
            {
                ProductId = p.Id,
                Sku = p.Sku,
                Name = p.Name,
                Category = p.Category,
                PriceUsd = p.PriceUsd,
                AbandonmentRate = p.AbandonmentRate
            })
            .ToListAsync(ct);
    }

    public async Task<HeatmapResponse> GetHeatmapAsync(DateTime localDate, CancellationToken ct)
    {
        var startLocal = new DateTime(localDate.Year, localDate.Month, localDate.Day, 0, 0, 0, DateTimeKind.Unspecified);
        var endLocal = startLocal.AddDays(1);

        var startUtc = ConvertLocalToUtc(startLocal);
        var endUtc = ConvertLocalToUtc(endLocal);

        var sessions = await _db.Sessions
            .AsNoTracking()
            .Where(s => s.TimestampUtc >= startUtc && s.TimestampUtc < endUtc)
            .Select(s => s.TimestampUtc)
            .ToListAsync(ct);

        var counts = new int[24];
        foreach (var utc in sessions)
        {
            var local = _time.ConvertUtcToServerLocal(utc);
            counts[local.Hour]++;
        }

        var response = new HeatmapResponse
        {
            Date = startLocal.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            Timezone = _time.TimezoneId,
            TotalSessions = sessions.Count
        };
        for (var hour = 0; hour < 24; hour++)
        {
            response.Buckets.Add(new HeatmapBucket
            {
                Hour = hour,
                SessionCount = counts[hour]
            });
        }
        return response;
    }

    public async Task<FunnelResponse> GetFunnelAsync(DateTime? fromUtc, DateTime? toUtc, CancellationToken ct)
    {
        var query = _db.Sessions.AsNoTracking();

        DateTime? from = fromUtc.HasValue ? ToUtc(fromUtc.Value) : null;
        DateTime? to = toUtc.HasValue ? ToUtc(toUtc.Value) : null;

        if (from.HasValue) query = query.Where(s => s.TimestampUtc >= from.Value);
        if (to.HasValue) query = query.Where(s => s.TimestampUtc <= to.Value);

        var grouped = await query
            .GroupBy(s => s.DeepestStageReached)
            .Select(g => new { Stage = g.Key, Count = g.Count() })
            .ToListAsync(ct);

        var byStage = grouped.ToDictionary(x => x.Stage, x => x.Count);

        var response = new FunnelResponse
        {
            FromUtc = from,
            ToUtc = to,
            TotalSessions = grouped.Sum(x => x.Count)
        };

        foreach (var stage in AllStages)
        {
            response.Stages.Add(new FunnelStageCount
            {
                Stage = stage,
                StageName = stage.ToString(),
                Count = byStage.GetValueOrDefault(stage, 0)
            });
        }
        return response;
    }

    private DateTime ConvertLocalToUtc(DateTime local)
    {
        // Probe via the formatter's known zone by going through TimeZoneInfo.
        var tz = ResolveTimeZone();
        var unspecified = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        return TimeZoneInfo.ConvertTimeToUtc(unspecified, tz);
    }

    private TimeZoneInfo ResolveTimeZone()
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(_time.TimezoneId);
        }
        catch
        {
            return TimeZoneInfo.Utc;
        }
    }

    private static DateTime ToUtc(DateTime input) => input.Kind switch
    {
        DateTimeKind.Utc => input,
        DateTimeKind.Local => input.ToUniversalTime(),
        _ => DateTime.SpecifyKind(input, DateTimeKind.Utc)
    };
}
