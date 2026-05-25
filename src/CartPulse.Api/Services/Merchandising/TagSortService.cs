using System.Text.Json;
using CartPulse.Api.Data;
using CartPulse.Api.Models;
using CartPulse.Api.Services.Recommendations;
using CartPulse.Api.Services.Versioning;
using CartPulse.Shared.Dtos.Merchandising;
using Microsoft.EntityFrameworkCore;

namespace CartPulse.Api.Services.Merchandising;

public interface ITagSortService
{
    Task<List<TagSortRuleResponse>> ListRulesAsync(string? channel, CancellationToken ct);
    Task<MerchResult<TagSortRuleResponse>> CreateRuleAsync(CreateTagSortRuleRequest request, Guid? actorId, CancellationToken ct);
    Task<MerchResult<TagSortRuleResponse>> UpdateRuleAsync(Guid id, UpdateTagSortRuleRequest request, Guid? actorId, CancellationToken ct);
    Task<MerchResult<TagSortRuleResponse>> DeleteRuleAsync(Guid id, Guid? actorId, CancellationToken ct);

    Task<StorefrontPreviewResponse> ResolveStorefrontAsync(string channel, string? visitorId, CancellationToken ct);
}

public sealed class TagSortService : ITagSortService
{
    public const string EntityType = "ProductTagSortRule";
    private const int MaxFeaturedProductsPerTag = 50;
    private const int ColdStartFeaturedLimit = 20;

    private readonly AppDbContext _db;
    private readonly IConfigVersionService _versions;
    private readonly IRecommendationService _recommendations;

    public TagSortService(
        AppDbContext db,
        IConfigVersionService versions,
        IRecommendationService recommendations)
    {
        _db = db;
        _versions = versions;
        _recommendations = recommendations;
    }

    public async Task<List<TagSortRuleResponse>> ListRulesAsync(string? channel, CancellationToken ct)
    {
        var q = _db.ProductTagSortRules.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(channel)) q = q.Where(r => r.Channel == channel);
        return await q.OrderBy(r => r.Channel).ThenBy(r => r.SortPriority).Select(r => Map(r)).ToListAsync(ct);
    }

    public async Task<MerchResult<TagSortRuleResponse>> CreateRuleAsync(CreateTagSortRuleRequest request, Guid? actorId, CancellationToken ct)
    {
        var channel = request.Channel.Trim();
        var tag = request.Tag.Trim();
        if (await _db.ProductTagSortRules.AnyAsync(r => r.Channel == channel && r.Tag == tag, ct))
        {
            return new MerchResult<TagSortRuleResponse>(MerchStatus.Conflict, "rule_taken",
                "A tag-sort rule already exists for this channel + tag.");
        }

        var rule = new ProductTagSortRule
        {
            Channel = channel,
            Tag = tag,
            SortPriority = request.SortPriority,
            SortDirection = request.SortDirection,
            Active = request.Active,
            UpdatedAtUtc = DateTime.UtcNow
        };
        _db.ProductTagSortRules.Add(rule);
        await _db.SaveChangesAsync(ct);
        await _versions.SnapshotAsync(EntityType, rule.Id.ToString(), Serialize(rule), actorId, "create", ct);
        return new MerchResult<TagSortRuleResponse>(MerchStatus.Success, Payload: Map(rule));
    }

    public async Task<MerchResult<TagSortRuleResponse>> UpdateRuleAsync(Guid id, UpdateTagSortRuleRequest request, Guid? actorId, CancellationToken ct)
    {
        var rule = await _db.ProductTagSortRules.FirstOrDefaultAsync(r => r.Id == id, ct);
        if (rule is null) return new MerchResult<TagSortRuleResponse>(MerchStatus.NotFound, "rule_not_found");

        rule.SortPriority = request.SortPriority;
        rule.SortDirection = request.SortDirection;
        rule.Active = request.Active;
        rule.UpdatedAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);
        await _versions.SnapshotAsync(EntityType, rule.Id.ToString(), Serialize(rule), actorId, "update", ct);
        return new MerchResult<TagSortRuleResponse>(MerchStatus.Success, Payload: Map(rule));
    }

    public async Task<MerchResult<TagSortRuleResponse>> DeleteRuleAsync(Guid id, Guid? actorId, CancellationToken ct)
    {
        var rule = await _db.ProductTagSortRules.FirstOrDefaultAsync(r => r.Id == id, ct);
        if (rule is null) return new MerchResult<TagSortRuleResponse>(MerchStatus.NotFound, "rule_not_found");
        var snapshot = Serialize(rule);
        _db.ProductTagSortRules.Remove(rule);
        await _db.SaveChangesAsync(ct);
        await _versions.SnapshotAsync(EntityType, id.ToString(), snapshot, actorId, "delete", ct);
        return new MerchResult<TagSortRuleResponse>(MerchStatus.Success);
    }

    public async Task<StorefrontPreviewResponse> ResolveStorefrontAsync(string channel, string? visitorId, CancellationToken ct)
    {
        var nowUtc = DateTime.UtcNow;
        channel = channel.Trim();

        var response = new StorefrontPreviewResponse
        {
            Channel = channel,
            GeneratedAtUtc = nowUtc
        };

        var slots = await _db.MerchandisingSlots.AsNoTracking()
            .Where(s => s.Channel == channel)
            .Join(_db.Campaigns.AsNoTracking().Where(c => c.Active && c.StartUtc <= nowUtc && c.EndUtc >= nowUtc),
                slot => slot.CampaignId,
                campaign => campaign.Id,
                (slot, campaign) => slot)
            .OrderBy(s => s.Position)
            .ToListAsync(ct);

        var productIds = slots.Where(s => s.ProductId.HasValue).Select(s => s.ProductId!.Value).Distinct().ToList();
        var productLookup = await _db.Products.AsNoTracking()
            .Where(p => productIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, ct);

        foreach (var slot in slots)
        {
            Product? product = null;
            if (slot.ProductId.HasValue) productLookup.TryGetValue(slot.ProductId.Value, out product);
            response.Slots.Add(new StorefrontSlotItem
            {
                SlotKey = slot.SlotKey,
                Position = slot.Position,
                ProductId = slot.ProductId,
                ProductSku = product?.Sku,
                ProductName = product?.Name,
                PriceUsd = product?.PriceUsd
            });
        }

        var ads = await _db.AdPlacements.AsNoTracking()
            .Where(a => a.Channel == channel && a.Active)
            .Join(_db.Campaigns.AsNoTracking().Where(c => c.Active && c.StartUtc <= nowUtc && c.EndUtc >= nowUtc),
                ad => ad.CampaignId,
                campaign => campaign.Id,
                (ad, campaign) => ad)
            .OrderBy(a => a.PlacementKey)
            .ToListAsync(ct);
        foreach (var ad in ads)
        {
            response.Ads.Add(new StorefrontAdItem
            {
                PlacementKey = ad.PlacementKey,
                Creative = ad.Creative,
                TargetUrl = ad.TargetUrl
            });
        }

        var flashSales = await _db.FlashSales.AsNoTracking()
            .Include(f => f.Product)
            .Where(f => f.StartUtc <= nowUtc && f.EndUtc >= nowUtc)
            .OrderBy(f => f.EndUtc)
            .ToListAsync(ct);
        foreach (var sale in flashSales)
        {
            response.ActiveFlashSales.Add(new StorefrontFlashSaleItem
            {
                ProductId = sale.ProductId,
                ProductSku = sale.Product?.Sku ?? string.Empty,
                ProductName = sale.Product?.Name ?? string.Empty,
                ReservedStockQuantity = sale.ReservedStockQuantity,
                SalePriceUsd = sale.SalePriceUsd,
                EndUtc = sale.EndUtc
            });
        }

        var rules = await _db.ProductTagSortRules.AsNoTracking()
            .Where(r => r.Channel == channel && r.Active)
            .OrderBy(r => r.SortPriority)
            .ToListAsync(ct);

        foreach (var rule in rules)
        {
            var query = _db.Products.AsNoTracking().Where(p => p.Category == rule.Tag);
            query = rule.SortDirection.Equals("Desc", StringComparison.OrdinalIgnoreCase)
                ? query.OrderByDescending(p => p.PriceUsd).ThenBy(p => p.Sku)
                : query.OrderBy(p => p.PriceUsd).ThenBy(p => p.Sku);

            var products = await query.Take(MaxFeaturedProductsPerTag).ToListAsync(ct);
            foreach (var product in products)
            {
                if (response.FeaturedProducts.Any(fp => fp.ProductId == product.Id)) continue;
                response.FeaturedProducts.Add(new StorefrontFeaturedProduct
                {
                    ProductId = product.Id,
                    Sku = product.Sku,
                    Name = product.Name,
                    Category = product.Category,
                    PriceUsd = product.PriceUsd,
                    SortPriority = rule.SortPriority,
                    SortDirection = rule.SortDirection
                });
            }
        }

        // Cold-start fallback: when nothing was surfaced for the channel and the visitor
        // has no behavioral history, populate featured products from the popularity ranker.
        if (response.FeaturedProducts.Count == 0)
        {
            var recommendations = await _recommendations.GetAsync(visitorId, category: null, ColdStartFeaturedLimit, ct);
            if (recommendations.Source == "cold-start")
            {
                foreach (var item in recommendations.Items)
                {
                    response.FeaturedProducts.Add(new StorefrontFeaturedProduct
                    {
                        ProductId = item.ProductId,
                        Sku = item.Sku,
                        Name = item.Name,
                        Category = item.Category,
                        PriceUsd = item.PriceUsd,
                        SortPriority = 0,
                        SortDirection = "Asc"
                    });
                }
            }
        }

        return response;
    }

    internal static TagSortRuleResponse Map(ProductTagSortRule r) => new()
    {
        Id = r.Id,
        Channel = r.Channel,
        Tag = r.Tag,
        SortPriority = r.SortPriority,
        SortDirection = r.SortDirection,
        Active = r.Active,
        UpdatedAtUtc = r.UpdatedAtUtc
    };

    internal static string Serialize(ProductTagSortRule r) => JsonSerializer.Serialize(new
    {
        r.Id, r.Channel, r.Tag, r.SortPriority, r.SortDirection, r.Active
    });
}
