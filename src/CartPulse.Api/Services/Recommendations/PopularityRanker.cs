using CartPulse.Api.Data;
using CartPulse.Api.Services.Rules;
using Microsoft.EntityFrameworkCore;

namespace CartPulse.Api.Services.Recommendations;

public sealed class ProductPopularity
{
    public Guid ProductId { get; init; }
    public string Sku { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string Category { get; init; } = string.Empty;
    public decimal PriceUsd { get; init; }
    public int Touches { get; init; }
}

public interface IPopularityRanker
{
    DateTime? LastRecomputedUtc { get; }
    int SnapshotSize { get; }

    Task<int> RecomputeAsync(CancellationToken ct);
    IReadOnlyList<ProductPopularity> GetTopByCategory(string category, int limit);
    IReadOnlyList<ProductPopularity> GetTopGlobal(int limit);
    IReadOnlyDictionary<Guid, ProductPopularity> Snapshot { get; }
}

public sealed class PopularityRanker : IPopularityRanker
{
    private readonly IServiceScopeFactory _scopeFactory;

    private volatile IReadOnlyList<ProductPopularity> _ordered = Array.Empty<ProductPopularity>();
    private volatile IReadOnlyDictionary<Guid, ProductPopularity> _byId =
        new Dictionary<Guid, ProductPopularity>();

    public DateTime? LastRecomputedUtc { get; private set; }
    public int SnapshotSize => _ordered.Count;

    public PopularityRanker(IServiceScopeFactory scopeFactory)
    {
        _scopeFactory = scopeFactory;
    }

    public IReadOnlyDictionary<Guid, ProductPopularity> Snapshot => _byId;

    public async Task<int> RecomputeAsync(CancellationToken ct)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var products = await db.Products.AsNoTracking().ToListAsync(ct);
        if (products.Count == 0)
        {
            _ordered = Array.Empty<ProductPopularity>();
            _byId = new Dictionary<Guid, ProductPopularity>();
            LastRecomputedUtc = DateTime.UtcNow;
            return 0;
        }

        var sessions = await db.Sessions
            .AsNoTracking()
            .Include(s => s.PageViews)
            .ToListAsync(ct);

        var knownSkus = new HashSet<string>(products.Select(p => p.Sku), StringComparer.OrdinalIgnoreCase);
        var skuToProduct = products.ToDictionary(p => p.Sku, p => p, StringComparer.OrdinalIgnoreCase);

        var touchesByProduct = new Dictionary<Guid, int>();
        foreach (var session in sessions)
        {
            var skus = AbandonmentRateCalculator.ExtractSkus(
                session.PageViews.Select(pv => pv.PageUrl),
                knownSkus);

            foreach (var sku in skus)
            {
                if (!skuToProduct.TryGetValue(sku, out var product)) continue;
                touchesByProduct[product.Id] = touchesByProduct.GetValueOrDefault(product.Id, 0) + 1;
            }
        }

        var ordered = products
            .Select(p => new ProductPopularity
            {
                ProductId = p.Id,
                Sku = p.Sku,
                Name = p.Name,
                Category = p.Category,
                PriceUsd = p.PriceUsd,
                Touches = touchesByProduct.GetValueOrDefault(p.Id, 0)
            })
            .OrderByDescending(p => p.Touches)
            .ThenBy(p => p.Sku, StringComparer.Ordinal)
            .ToList();

        _ordered = ordered;
        _byId = ordered.ToDictionary(p => p.ProductId);
        LastRecomputedUtc = DateTime.UtcNow;
        return ordered.Count;
    }

    public IReadOnlyList<ProductPopularity> GetTopByCategory(string category, int limit)
    {
        if (string.IsNullOrWhiteSpace(category)) return Array.Empty<ProductPopularity>();
        var capped = Math.Max(0, limit);
        var snapshot = _ordered;
        var result = new List<ProductPopularity>(capped);
        foreach (var item in snapshot)
        {
            if (string.Equals(item.Category, category, StringComparison.OrdinalIgnoreCase))
            {
                result.Add(item);
                if (result.Count >= capped) break;
            }
        }
        return result;
    }

    public IReadOnlyList<ProductPopularity> GetTopGlobal(int limit)
    {
        var capped = Math.Max(0, limit);
        var snapshot = _ordered;
        if (snapshot.Count <= capped) return snapshot;
        var result = new List<ProductPopularity>(capped);
        for (var i = 0; i < capped; i++) result.Add(snapshot[i]);
        return result;
    }
}
