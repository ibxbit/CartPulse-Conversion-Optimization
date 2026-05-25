using CartPulse.Api.Data;
using CartPulse.Api.Services.Rules;
using Microsoft.EntityFrameworkCore;

namespace CartPulse.Api.Services.Recommendations;

public sealed class RecommendationResult
{
    public string Source { get; init; } = string.Empty; // "personalized" | "cold-start"
    public string? VisitorId { get; init; }
    public string? Category { get; init; }
    public DateTime? PopularityRecomputedUtc { get; init; }
    public IReadOnlyList<ProductPopularity> Items { get; init; } = Array.Empty<ProductPopularity>();
}

public interface IRecommendationService
{
    public const int DefaultLimit = 10;
    public const int MaxLimit = 50;

    Task<RecommendationResult> GetAsync(string? visitorId, string? category, int? limit, CancellationToken ct);
}

public sealed class RecommendationService : IRecommendationService
{
    private readonly AppDbContext _db;
    private readonly IPopularityRanker _ranker;

    public RecommendationService(AppDbContext db, IPopularityRanker ranker)
    {
        _db = db;
        _ranker = ranker;
    }

    public async Task<RecommendationResult> GetAsync(
        string? visitorId,
        string? category,
        int? limit,
        CancellationToken ct)
    {
        var capped = Math.Clamp(
            limit ?? IRecommendationService.DefaultLimit,
            1,
            IRecommendationService.MaxLimit);

        var hasHistory = !string.IsNullOrWhiteSpace(visitorId)
            && await _db.Sessions.AnyAsync(s => s.VisitorId == visitorId, ct);

        if (!hasHistory)
        {
            var coldStart = !string.IsNullOrWhiteSpace(category)
                ? _ranker.GetTopByCategory(category!, capped)
                : _ranker.GetTopGlobal(capped);

            return new RecommendationResult
            {
                Source = "cold-start",
                VisitorId = visitorId,
                Category = category,
                PopularityRecomputedUtc = _ranker.LastRecomputedUtc,
                Items = coldStart
            };
        }

        // Personalized: identify products the visitor has touched, infer their categories,
        // then return popular items from those categories that the visitor has not yet seen.
        var pageUrls = await _db.Sessions
            .AsNoTracking()
            .Where(s => s.VisitorId == visitorId)
            .SelectMany(s => s.PageViews.Select(pv => pv.PageUrl))
            .ToListAsync(ct);

        var snapshot = _ranker.Snapshot;
        var snapshotBySku = snapshot.Values.ToDictionary(p => p.Sku, StringComparer.OrdinalIgnoreCase);
        var knownSkus = new HashSet<string>(snapshotBySku.Keys, StringComparer.OrdinalIgnoreCase);

        var visitedSkus = AbandonmentRateCalculator.ExtractSkus(pageUrls, knownSkus);
        var visitedCategoryWeights = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var sku in visitedSkus)
        {
            if (snapshotBySku.TryGetValue(sku, out var prod) && !string.IsNullOrEmpty(prod.Category))
            {
                visitedCategoryWeights[prod.Category] =
                    visitedCategoryWeights.GetValueOrDefault(prod.Category, 0) + 1;
            }
        }

        // Optional category filter narrows the recommendation pool.
        IEnumerable<string> targetCategories = visitedCategoryWeights
            .OrderByDescending(kv => kv.Value)
            .Select(kv => kv.Key);

        if (!string.IsNullOrWhiteSpace(category))
        {
            targetCategories = targetCategories.Where(c => string.Equals(c, category, StringComparison.OrdinalIgnoreCase));
            if (!targetCategories.Any())
            {
                targetCategories = new[] { category! };
            }
        }

        var picked = new List<ProductPopularity>(capped);
        var seen = new HashSet<Guid>();
        foreach (var cat in targetCategories)
        {
            if (picked.Count >= capped) break;
            foreach (var item in _ranker.GetTopByCategory(cat, capped))
            {
                if (picked.Count >= capped) break;
                if (visitedSkus.Contains(item.Sku)) continue;
                if (!seen.Add(item.ProductId)) continue;
                picked.Add(item);
            }
        }

        // Top up with global popularity if visitor's category pool didn't yield enough.
        if (picked.Count < capped)
        {
            foreach (var item in _ranker.GetTopGlobal(capped * 4))
            {
                if (picked.Count >= capped) break;
                if (visitedSkus.Contains(item.Sku)) continue;
                if (!seen.Add(item.ProductId)) continue;
                picked.Add(item);
            }
        }

        return new RecommendationResult
        {
            Source = "personalized",
            VisitorId = visitorId,
            Category = category,
            PopularityRecomputedUtc = _ranker.LastRecomputedUtc,
            Items = picked
        };
    }
}
