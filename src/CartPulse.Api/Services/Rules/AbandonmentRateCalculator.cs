using CartPulse.Api.Data;
using CartPulse.Shared.Enums;
using Microsoft.EntityFrameworkCore;

namespace CartPulse.Api.Services.Rules;

public interface IAbandonmentRateCalculator
{
    Task<int> RecomputeAllAsync(CancellationToken ct);
}

public sealed class AbandonmentRateCalculator : IAbandonmentRateCalculator
{
    private readonly AppDbContext _db;

    public AbandonmentRateCalculator(AppDbContext db)
    {
        _db = db;
    }

    public async Task<int> RecomputeAllAsync(CancellationToken ct)
    {
        var products = await _db.Products.ToListAsync(ct);
        if (products.Count == 0) return 0;

        var sessions = await _db.Sessions
            .AsNoTracking()
            .Include(s => s.PageViews)
            .ToListAsync(ct);

        var skuTotals = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var skuAbandoned = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        var skuSet = new HashSet<string>(products.Select(p => p.Sku), StringComparer.OrdinalIgnoreCase);

        foreach (var session in sessions)
        {
            var skusTouched = ExtractSkus(session.PageViews.Select(pv => pv.PageUrl), skuSet);
            if (skusTouched.Count == 0) continue;

            var abandoned = session.DeepestStageReached < FunnelStage.CheckoutComplete;
            foreach (var sku in skusTouched)
            {
                Increment(skuTotals, sku, 1);
                if (abandoned)
                {
                    Increment(skuAbandoned, sku, 1);
                }
            }
        }

        var updated = 0;
        var nowUtc = DateTime.UtcNow;
        foreach (var product in products)
        {
            var total = skuTotals.GetValueOrDefault(product.Sku, 0);
            var abandoned = skuAbandoned.GetValueOrDefault(product.Sku, 0);
            var rate = total == 0 ? 0m : Math.Round((decimal)abandoned / total, 4);

            if (product.AbandonmentRate != rate)
            {
                product.AbandonmentRate = rate;
                product.UpdatedAtUtc = nowUtc;
                updated++;
            }
        }

        if (updated > 0)
        {
            await _db.SaveChangesAsync(ct);
        }
        return updated;
    }

    internal static HashSet<string> ExtractSkus(IEnumerable<string> pageUrls, HashSet<string> knownSkus)
    {
        var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in pageUrls)
        {
            if (string.IsNullOrWhiteSpace(raw)) continue;
            var normalized = raw.Trim();
            if (normalized.StartsWith("/", StringComparison.Ordinal))
            {
                normalized = normalized.Substring(1);
            }
            var segments = normalized.Split(new[] { '/', '?', '#' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (var seg in segments)
            {
                if (knownSkus.Contains(seg))
                {
                    found.Add(seg);
                }
            }
        }
        return found;
    }

    private static void Increment(Dictionary<string, int> counter, string key, int delta)
    {
        counter[key] = counter.GetValueOrDefault(key, 0) + delta;
    }
}
