using System.Text.Json;
using CartPulse.Api.Data;
using CartPulse.Api.Models;
using CartPulse.Api.Services.Versioning;
using CartPulse.Shared.Dtos.Merchandising;
using Microsoft.EntityFrameworkCore;

namespace CartPulse.Api.Services.Merchandising;

public interface ISlotService
{
    Task<List<SlotResponse>> ListSlotsAsync(Guid? campaignId, string? channel, CancellationToken ct);
    Task<MerchResult<SlotResponse>> CreateSlotAsync(CreateSlotRequest request, Guid? actorId, CancellationToken ct);
    Task<MerchResult<SlotResponse>> UpdateSlotAsync(Guid id, UpdateSlotRequest request, Guid? actorId, CancellationToken ct);
    Task<MerchResult<SlotResponse>> DeleteSlotAsync(Guid id, Guid? actorId, CancellationToken ct);

    Task<List<AdPlacementResponse>> ListAdsAsync(Guid? campaignId, string? channel, CancellationToken ct);
    Task<MerchResult<AdPlacementResponse>> CreateAdAsync(CreateAdPlacementRequest request, Guid? actorId, CancellationToken ct);
    Task<MerchResult<AdPlacementResponse>> UpdateAdAsync(Guid id, UpdateAdPlacementRequest request, Guid? actorId, CancellationToken ct);
    Task<MerchResult<AdPlacementResponse>> DeleteAdAsync(Guid id, Guid? actorId, CancellationToken ct);
}

public sealed class SlotService : ISlotService
{
    public const string SlotEntityType = "MerchandisingSlot";
    public const string AdEntityType = "AdPlacement";

    private readonly AppDbContext _db;
    private readonly IConfigVersionService _versions;

    public SlotService(AppDbContext db, IConfigVersionService versions)
    {
        _db = db;
        _versions = versions;
    }

    // ---------- MerchandisingSlot ----------

    public async Task<List<SlotResponse>> ListSlotsAsync(Guid? campaignId, string? channel, CancellationToken ct)
    {
        var q = _db.MerchandisingSlots.AsNoTracking()
            .Join(_db.Products.AsNoTracking().DefaultIfEmpty(),
                slot => slot.ProductId,
                product => (Guid?)product.Id,
                (slot, product) => new { slot, product });

        if (campaignId.HasValue) q = q.Where(x => x.slot.CampaignId == campaignId.Value);
        if (!string.IsNullOrWhiteSpace(channel)) q = q.Where(x => x.slot.Channel == channel);

        var rows = await q.OrderBy(x => x.slot.Channel).ThenBy(x => x.slot.Position).ToListAsync(ct);
        return rows.Select(x => Map(x.slot, x.product?.Sku)).ToList();
    }

    public async Task<MerchResult<SlotResponse>> CreateSlotAsync(CreateSlotRequest request, Guid? actorId, CancellationToken ct)
    {
        if (!await _db.Campaigns.AnyAsync(c => c.Id == request.CampaignId, ct))
        {
            return new MerchResult<SlotResponse>(MerchStatus.NotFound, "campaign_not_found");
        }
        if (request.ProductId.HasValue && !await _db.Products.AnyAsync(p => p.Id == request.ProductId.Value, ct))
        {
            return new MerchResult<SlotResponse>(MerchStatus.NotFound, "product_not_found");
        }

        var channel = request.Channel.Trim();
        var slotKey = request.SlotKey.Trim();
        if (await _db.MerchandisingSlots.AnyAsync(
                s => s.CampaignId == request.CampaignId && s.Channel == channel && s.SlotKey == slotKey, ct))
        {
            return new MerchResult<SlotResponse>(MerchStatus.Conflict, "slot_taken", "A slot with that key already exists for the channel.");
        }

        var slot = new MerchandisingSlot
        {
            CampaignId = request.CampaignId,
            Channel = channel,
            SlotKey = slotKey,
            ProductId = request.ProductId,
            Position = request.Position,
            UpdatedAtUtc = DateTime.UtcNow
        };
        _db.MerchandisingSlots.Add(slot);
        await _db.SaveChangesAsync(ct);

        var sku = await ResolveSku(slot.ProductId, ct);
        await _versions.SnapshotAsync(SlotEntityType, slot.Id.ToString(), Serialize(slot), actorId, "create", ct);
        return new MerchResult<SlotResponse>(MerchStatus.Success, Payload: Map(slot, sku));
    }

    public async Task<MerchResult<SlotResponse>> UpdateSlotAsync(Guid id, UpdateSlotRequest request, Guid? actorId, CancellationToken ct)
    {
        var slot = await _db.MerchandisingSlots.FirstOrDefaultAsync(s => s.Id == id, ct);
        if (slot is null) return new MerchResult<SlotResponse>(MerchStatus.NotFound, "slot_not_found");

        if (request.ProductId.HasValue && !await _db.Products.AnyAsync(p => p.Id == request.ProductId.Value, ct))
        {
            return new MerchResult<SlotResponse>(MerchStatus.NotFound, "product_not_found");
        }

        slot.ProductId = request.ProductId;
        slot.Position = request.Position;
        slot.UpdatedAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);

        var sku = await ResolveSku(slot.ProductId, ct);
        await _versions.SnapshotAsync(SlotEntityType, slot.Id.ToString(), Serialize(slot), actorId, "update", ct);
        return new MerchResult<SlotResponse>(MerchStatus.Success, Payload: Map(slot, sku));
    }

    public async Task<MerchResult<SlotResponse>> DeleteSlotAsync(Guid id, Guid? actorId, CancellationToken ct)
    {
        var slot = await _db.MerchandisingSlots.FirstOrDefaultAsync(s => s.Id == id, ct);
        if (slot is null) return new MerchResult<SlotResponse>(MerchStatus.NotFound, "slot_not_found");
        var snapshot = Serialize(slot);
        _db.MerchandisingSlots.Remove(slot);
        await _db.SaveChangesAsync(ct);
        await _versions.SnapshotAsync(SlotEntityType, id.ToString(), snapshot, actorId, "delete", ct);
        return new MerchResult<SlotResponse>(MerchStatus.Success);
    }

    // ---------- AdPlacement ----------

    public async Task<List<AdPlacementResponse>> ListAdsAsync(Guid? campaignId, string? channel, CancellationToken ct)
    {
        var q = _db.AdPlacements.AsNoTracking();
        if (campaignId.HasValue) q = q.Where(a => a.CampaignId == campaignId.Value);
        if (!string.IsNullOrWhiteSpace(channel)) q = q.Where(a => a.Channel == channel);
        return await q.OrderBy(a => a.Channel).ThenBy(a => a.PlacementKey).Select(a => Map(a)).ToListAsync(ct);
    }

    public async Task<MerchResult<AdPlacementResponse>> CreateAdAsync(CreateAdPlacementRequest request, Guid? actorId, CancellationToken ct)
    {
        if (!await _db.Campaigns.AnyAsync(c => c.Id == request.CampaignId, ct))
        {
            return new MerchResult<AdPlacementResponse>(MerchStatus.NotFound, "campaign_not_found");
        }
        var channel = request.Channel.Trim();
        var key = request.PlacementKey.Trim();
        if (await _db.AdPlacements.AnyAsync(
                a => a.CampaignId == request.CampaignId && a.Channel == channel && a.PlacementKey == key, ct))
        {
            return new MerchResult<AdPlacementResponse>(MerchStatus.Conflict, "placement_taken");
        }

        var ad = new AdPlacement
        {
            CampaignId = request.CampaignId,
            Channel = channel,
            PlacementKey = key,
            Creative = request.Creative,
            TargetUrl = request.TargetUrl,
            Active = request.Active,
            UpdatedAtUtc = DateTime.UtcNow
        };
        _db.AdPlacements.Add(ad);
        await _db.SaveChangesAsync(ct);
        await _versions.SnapshotAsync(AdEntityType, ad.Id.ToString(), Serialize(ad), actorId, "create", ct);
        return new MerchResult<AdPlacementResponse>(MerchStatus.Success, Payload: Map(ad));
    }

    public async Task<MerchResult<AdPlacementResponse>> UpdateAdAsync(Guid id, UpdateAdPlacementRequest request, Guid? actorId, CancellationToken ct)
    {
        var ad = await _db.AdPlacements.FirstOrDefaultAsync(a => a.Id == id, ct);
        if (ad is null) return new MerchResult<AdPlacementResponse>(MerchStatus.NotFound, "placement_not_found");

        ad.Creative = request.Creative;
        ad.TargetUrl = request.TargetUrl;
        ad.Active = request.Active;
        ad.UpdatedAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);
        await _versions.SnapshotAsync(AdEntityType, ad.Id.ToString(), Serialize(ad), actorId, "update", ct);
        return new MerchResult<AdPlacementResponse>(MerchStatus.Success, Payload: Map(ad));
    }

    public async Task<MerchResult<AdPlacementResponse>> DeleteAdAsync(Guid id, Guid? actorId, CancellationToken ct)
    {
        var ad = await _db.AdPlacements.FirstOrDefaultAsync(a => a.Id == id, ct);
        if (ad is null) return new MerchResult<AdPlacementResponse>(MerchStatus.NotFound, "placement_not_found");
        var snapshot = Serialize(ad);
        _db.AdPlacements.Remove(ad);
        await _db.SaveChangesAsync(ct);
        await _versions.SnapshotAsync(AdEntityType, id.ToString(), snapshot, actorId, "delete", ct);
        return new MerchResult<AdPlacementResponse>(MerchStatus.Success);
    }

    private async Task<string?> ResolveSku(Guid? productId, CancellationToken ct)
    {
        if (!productId.HasValue) return null;
        return await _db.Products.AsNoTracking()
            .Where(p => p.Id == productId.Value)
            .Select(p => p.Sku)
            .FirstOrDefaultAsync(ct);
    }

    internal static SlotResponse Map(MerchandisingSlot s, string? sku) => new()
    {
        Id = s.Id,
        CampaignId = s.CampaignId,
        Channel = s.Channel,
        SlotKey = s.SlotKey,
        ProductId = s.ProductId,
        ProductSku = sku,
        Position = s.Position,
        UpdatedAtUtc = s.UpdatedAtUtc
    };

    internal static AdPlacementResponse Map(AdPlacement a) => new()
    {
        Id = a.Id,
        CampaignId = a.CampaignId,
        Channel = a.Channel,
        PlacementKey = a.PlacementKey,
        Creative = a.Creative,
        TargetUrl = a.TargetUrl,
        Active = a.Active,
        UpdatedAtUtc = a.UpdatedAtUtc
    };

    internal static string Serialize(MerchandisingSlot s) => JsonSerializer.Serialize(new
    {
        s.Id, s.CampaignId, s.Channel, s.SlotKey, s.ProductId, s.Position
    });

    internal static string Serialize(AdPlacement a) => JsonSerializer.Serialize(new
    {
        a.Id, a.CampaignId, a.Channel, a.PlacementKey, a.Creative, a.TargetUrl, a.Active
    });
}
