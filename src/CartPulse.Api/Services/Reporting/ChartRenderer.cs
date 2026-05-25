using CartPulse.Api.Data;
using CartPulse.Shared.Dtos.Reports;
using CartPulse.Shared.Enums;
using Microsoft.EntityFrameworkCore;

namespace CartPulse.Api.Services.Reporting;

public enum ReportChartType
{
    HorizontalBar = 0,
    VerticalBar = 1,
    Funnel = 2,
    Table = 3
}

public sealed class ReportChartPoint
{
    public string Label { get; set; } = string.Empty;
    public decimal Value { get; set; }
    public string? Hint { get; set; }
}

public sealed class ReportChart
{
    public string Title { get; set; } = string.Empty;
    public string? Subtitle { get; set; }
    public ReportChartType Type { get; set; }
    public List<ReportChartPoint> Points { get; set; } = new();
}

public interface IChartRenderer
{
    Task<List<ReportChart>> GenerateAsync(ReportExportRequest filter, DateTime fromUtc, DateTime toUtc, CancellationToken ct);
}

public sealed class ChartRenderer : IChartRenderer
{
    private const int TopProductsForPerProductCharts = 10;

    private readonly AppDbContext _db;

    public ChartRenderer(AppDbContext db)
    {
        _db = db;
    }

    public async Task<List<ReportChart>> GenerateAsync(
        ReportExportRequest filter,
        DateTime fromUtc,
        DateTime toUtc,
        CancellationToken ct)
    {
        var charts = new List<ReportChart>();

        charts.Add(await BuildFunnelChartAsync(fromUtc, toUtc, ct));
        charts.Add(await BuildSessionsPerDayChartAsync(fromUtc, toUtc, ct));
        charts.Add(await BuildHourlyDistributionChartAsync(fromUtc, toUtc, ct));
        charts.Add(await BuildTopAbandonedProductsChartAsync(filter.ProductCategory, ct));
        charts.Add(await BuildAbandonmentByCategoryChartAsync(fromUtc, toUtc, ct));
        charts.Add(await BuildTopInterventionTriggersChartAsync(fromUtc, toUtc, ct));

        // Per-AbandonmentCategory tag count over the window (filtered if abandonmentType is set).
        var abandonmentCategories = filter.AbandonmentType.HasValue
            ? new[] { filter.AbandonmentType.Value }
            : Enum.GetValues<AbandonmentCategory>();

        foreach (var category in abandonmentCategories)
        {
            charts.Add(await BuildPerAbandonmentCategoryChartAsync(category, fromUtc, toUtc, ct));
        }

        // Per-product session-touch charts for top products in scope (deterministic by SKU).
        var perProductCharts = await BuildPerProductChartsAsync(filter.ProductCategory, fromUtc, toUtc, ct);
        charts.AddRange(perProductCharts);

        return charts;
    }

    private async Task<ReportChart> BuildFunnelChartAsync(DateTime fromUtc, DateTime toUtc, CancellationToken ct)
    {
        var grouped = await _db.Sessions
            .AsNoTracking()
            .Where(s => s.TimestampUtc >= fromUtc && s.TimestampUtc <= toUtc)
            .GroupBy(s => s.DeepestStageReached)
            .Select(g => new { Stage = g.Key, Count = g.Count() })
            .ToListAsync(ct);
        var byStage = grouped.ToDictionary(x => x.Stage, x => x.Count);

        var chart = new ReportChart
        {
            Title = "Checkout Funnel",
            Subtitle = "Sessions by deepest stage reached",
            Type = ReportChartType.Funnel
        };
        foreach (var stage in new[] { FunnelStage.Browse, FunnelStage.ProductView, FunnelStage.AddToCart, FunnelStage.Checkout, FunnelStage.CheckoutComplete })
        {
            chart.Points.Add(new ReportChartPoint
            {
                Label = stage.ToString(),
                Value = byStage.GetValueOrDefault(stage, 0)
            });
        }
        return chart;
    }

    private async Task<ReportChart> BuildSessionsPerDayChartAsync(DateTime fromUtc, DateTime toUtc, CancellationToken ct)
    {
        var rows = await _db.Sessions
            .AsNoTracking()
            .Where(s => s.TimestampUtc >= fromUtc && s.TimestampUtc <= toUtc)
            .Select(s => s.TimestampUtc)
            .ToListAsync(ct);

        var byDay = rows
            .GroupBy(t => t.Date)
            .OrderBy(g => g.Key)
            .Select(g => new ReportChartPoint
            {
                Label = g.Key.ToString("yyyy-MM-dd"),
                Value = g.Count()
            })
            .ToList();

        return new ReportChart
        {
            Title = "Sessions per Day",
            Subtitle = $"{fromUtc:yyyy-MM-dd} to {toUtc:yyyy-MM-dd} (UTC)",
            Type = ReportChartType.VerticalBar,
            Points = byDay
        };
    }

    private async Task<ReportChart> BuildHourlyDistributionChartAsync(DateTime fromUtc, DateTime toUtc, CancellationToken ct)
    {
        var stamps = await _db.Sessions
            .AsNoTracking()
            .Where(s => s.TimestampUtc >= fromUtc && s.TimestampUtc <= toUtc)
            .Select(s => s.TimestampUtc)
            .ToListAsync(ct);

        var counts = new int[24];
        foreach (var t in stamps) counts[t.Hour]++;

        var chart = new ReportChart
        {
            Title = "Sessions by Hour-of-Day (UTC)",
            Type = ReportChartType.VerticalBar
        };
        for (var h = 0; h < 24; h++)
        {
            chart.Points.Add(new ReportChartPoint
            {
                Label = h.ToString("D2"),
                Value = counts[h]
            });
        }
        return chart;
    }

    private async Task<ReportChart> BuildTopAbandonedProductsChartAsync(string? productCategory, CancellationToken ct)
    {
        var q = _db.Products.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(productCategory))
        {
            q = q.Where(p => p.Category == productCategory);
        }

        // SQLite cannot ORDER BY decimal server-side; materialize then sort.
        // SQL Server keeps the original push-down query plan.
        List<CartPulse.Api.Models.Product> rows;
        if (_db.IsSqlite())
        {
            var all = await q.ToListAsync(ct);
            rows = all
                .OrderByDescending(p => p.AbandonmentRate)
                .ThenBy(p => p.Sku)
                .Take(10)
                .ToList();
        }
        else
        {
            rows = await q
                .OrderByDescending(p => p.AbandonmentRate)
                .ThenBy(p => p.Sku)
                .Take(10)
                .ToListAsync(ct);
        }

        return new ReportChart
        {
            Title = "Top Abandoned Products",
            Subtitle = string.IsNullOrWhiteSpace(productCategory) ? "All categories" : $"Category: {productCategory}",
            Type = ReportChartType.HorizontalBar,
            Points = rows.Select(r => new ReportChartPoint
            {
                Label = r.Sku,
                Value = Math.Round(r.AbandonmentRate * 100m, 2),
                Hint = r.Name
            }).ToList()
        };
    }

    private async Task<ReportChart> BuildAbandonmentByCategoryChartAsync(DateTime fromUtc, DateTime toUtc, CancellationToken ct)
    {
        var grouped = await _db.SessionAbandonmentTags
            .AsNoTracking()
            .Where(t => t.CreatedAtUtc >= fromUtc && t.CreatedAtUtc <= toUtc)
            .GroupBy(t => t.Category)
            .Select(g => new { Category = g.Key, Count = g.Count() })
            .ToListAsync(ct);

        var byCat = grouped.ToDictionary(x => x.Category, x => x.Count);

        var chart = new ReportChart
        {
            Title = "Abandonment Tags by Category",
            Subtitle = "Tags written by the rule engine in window",
            Type = ReportChartType.HorizontalBar
        };
        foreach (var cat in Enum.GetValues<AbandonmentCategory>())
        {
            chart.Points.Add(new ReportChartPoint
            {
                Label = cat.ToString(),
                Value = byCat.GetValueOrDefault(cat, 0)
            });
        }
        return chart;
    }

    private async Task<ReportChart> BuildTopInterventionTriggersChartAsync(DateTime fromUtc, DateTime toUtc, CancellationToken ct)
    {
        var grouped = await _db.InterventionTriggers
            .AsNoTracking()
            .Where(t => t.TriggeredAtUtc >= fromUtc && t.TriggeredAtUtc <= toUtc)
            .GroupBy(t => t.InterventionId)
            .Select(g => new { Id = g.Key, Count = g.Count() })
            .OrderByDescending(g => g.Count)
            .Take(10)
            .ToListAsync(ct);

        var ids = grouped.Select(g => g.Id).ToList();
        var names = await _db.Interventions
            .AsNoTracking()
            .Where(i => ids.Contains(i.Id))
            .ToDictionaryAsync(i => i.Id, i => i.Name, ct);

        return new ReportChart
        {
            Title = "Top Interventions by Triggers",
            Type = ReportChartType.HorizontalBar,
            Points = grouped.Select(g => new ReportChartPoint
            {
                Label = names.GetValueOrDefault(g.Id, g.Id.ToString("N")[..8]),
                Value = g.Count
            }).ToList()
        };
    }

    private async Task<ReportChart> BuildPerAbandonmentCategoryChartAsync(
        AbandonmentCategory category,
        DateTime fromUtc,
        DateTime toUtc,
        CancellationToken ct)
    {
        var rows = await _db.SessionAbandonmentTags
            .AsNoTracking()
            .Where(t => t.Category == category && t.CreatedAtUtc >= fromUtc && t.CreatedAtUtc <= toUtc)
            .Select(t => t.CreatedAtUtc)
            .ToListAsync(ct);

        var byDay = rows
            .GroupBy(t => t.Date)
            .OrderBy(g => g.Key)
            .Select(g => new ReportChartPoint
            {
                Label = g.Key.ToString("yyyy-MM-dd"),
                Value = g.Count()
            })
            .ToList();

        return new ReportChart
        {
            Title = $"{category} Tags per Day",
            Subtitle = $"AbandonmentCategory = {category}",
            Type = ReportChartType.VerticalBar,
            Points = byDay
        };
    }

    private async Task<List<ReportChart>> BuildPerProductChartsAsync(
        string? productCategory,
        DateTime fromUtc,
        DateTime toUtc,
        CancellationToken ct)
    {
        var query = _db.Products.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(productCategory))
        {
            query = query.Where(p => p.Category == productCategory);
        }

        // SQLite cannot ORDER BY decimal server-side; materialize then sort.
        List<CartPulse.Api.Models.Product> topProducts;
        if (_db.IsSqlite())
        {
            var all = await query.ToListAsync(ct);
            topProducts = all
                .OrderByDescending(p => p.AbandonmentRate)
                .ThenBy(p => p.Sku)
                .Take(TopProductsForPerProductCharts)
                .ToList();
        }
        else
        {
            topProducts = await query
                .OrderByDescending(p => p.AbandonmentRate)
                .ThenBy(p => p.Sku)
                .Take(TopProductsForPerProductCharts)
                .ToListAsync(ct);
        }

        if (topProducts.Count == 0) return new List<ReportChart>();

        var skuSet = new HashSet<string>(topProducts.Select(p => p.Sku), StringComparer.OrdinalIgnoreCase);

        // Pull all page views in window once; bucket by day per SKU.
        var pageViews = await _db.SessionPageViews
            .AsNoTracking()
            .Where(pv => pv.EnteredAtUtc >= fromUtc && pv.EnteredAtUtc <= toUtc)
            .Select(pv => new { pv.PageUrl, pv.EnteredAtUtc })
            .ToListAsync(ct);

        var charts = new List<ReportChart>(topProducts.Count);
        foreach (var product in topProducts)
        {
            var byDay = pageViews
                .Where(pv => UrlContainsSku(pv.PageUrl, product.Sku))
                .GroupBy(pv => pv.EnteredAtUtc.Date)
                .OrderBy(g => g.Key)
                .Select(g => new ReportChartPoint
                {
                    Label = g.Key.ToString("yyyy-MM-dd"),
                    Value = g.Count()
                })
                .ToList();

            charts.Add(new ReportChart
            {
                Title = $"Page Views per Day — {product.Sku}",
                Subtitle = product.Name,
                Type = ReportChartType.VerticalBar,
                Points = byDay
            });
        }
        return charts;
    }

    private static bool UrlContainsSku(string? url, string sku)
    {
        if (string.IsNullOrWhiteSpace(url)) return false;
        var normalized = url.Trim();
        if (normalized.StartsWith("/", StringComparison.Ordinal)) normalized = normalized[1..];
        var segments = normalized.Split(new[] { '/', '?', '#' }, StringSplitOptions.RemoveEmptyEntries);
        foreach (var s in segments)
        {
            if (string.Equals(s, sku, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }
}
