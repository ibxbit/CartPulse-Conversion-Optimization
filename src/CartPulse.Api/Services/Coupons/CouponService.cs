using System.Text.Json;
using CartPulse.Api.Data;
using CartPulse.Api.Models;
using CartPulse.Api.Services.Versioning;
using CartPulse.Shared.Dtos.Coupons;
using CartPulse.Shared.Enums;
using Microsoft.EntityFrameworkCore;

namespace CartPulse.Api.Services.Coupons;

public enum CouponOpStatus
{
    Success = 0,
    NotFound = 1,
    Conflict = 2,
    Validation = 3
}

public sealed record CouponOpResult(
    CouponOpStatus Status,
    string? ErrorCode = null,
    string? Message = null,
    CouponResponse? Payload = null);

public interface ICouponService
{
    Task<List<CouponResponse>> ListAsync(Guid? campaignId, bool? activeOnly, CancellationToken ct);
    Task<CouponResponse?> GetAsync(Guid id, CancellationToken ct);
    Task<CouponResponse?> GetByCodeAsync(string code, CancellationToken ct);
    Task<CouponOpResult> CreateAsync(CreateCouponRequest request, Guid? actorId, CancellationToken ct);
    Task<CouponOpResult> UpdateAsync(Guid id, UpdateCouponRequest request, Guid? actorId, CancellationToken ct);
    Task<CouponOpResult> DeleteAsync(Guid id, Guid? actorId, CancellationToken ct);
    Task<CouponRedeemResponse> RedeemAsync(string code, CouponRedeemRequest request, CancellationToken ct);
}

public sealed class CouponService : ICouponService
{
    public const string EntityType = "Coupon";

    private readonly AppDbContext _db;
    private readonly IConfigVersionService _versions;
    private readonly ICouponEligibilityResolver _eligibility;

    public CouponService(
        AppDbContext db,
        IConfigVersionService versions,
        ICouponEligibilityResolver eligibility)
    {
        _db = db;
        _versions = versions;
        _eligibility = eligibility;
    }

    public async Task<List<CouponResponse>> ListAsync(Guid? campaignId, bool? activeOnly, CancellationToken ct)
    {
        var q = _db.Coupons.AsNoTracking().AsQueryable();
        if (campaignId.HasValue) q = q.Where(c => c.CampaignId == campaignId.Value);
        if (activeOnly == true) q = q.Where(c => c.Active);

        var rows = await q.OrderBy(c => c.Code).ToListAsync(ct);
        if (rows.Count == 0) return new List<CouponResponse>();

        var ids = rows.Select(c => c.Id).ToList();
        var counts = await _db.CouponRedemptions
            .Where(r => ids.Contains(r.CouponId))
            .GroupBy(r => r.CouponId)
            .Select(g => new { CouponId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.CouponId, x => x.Count, ct);

        return rows.Select(c => Map(c, counts.GetValueOrDefault(c.Id, 0))).ToList();
    }

    public async Task<CouponResponse?> GetAsync(Guid id, CancellationToken ct)
    {
        var coupon = await _db.Coupons.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, ct);
        if (coupon is null) return null;
        var count = await _db.CouponRedemptions.CountAsync(r => r.CouponId == coupon.Id, ct);
        return Map(coupon, count);
    }

    public async Task<CouponResponse?> GetByCodeAsync(string code, CancellationToken ct)
    {
        var coupon = await _db.Coupons.AsNoTracking().FirstOrDefaultAsync(c => c.Code == code, ct);
        if (coupon is null) return null;
        var count = await _db.CouponRedemptions.CountAsync(r => r.CouponId == coupon.Id, ct);
        return Map(coupon, count);
    }

    public async Task<CouponOpResult> CreateAsync(CreateCouponRequest request, Guid? actorId, CancellationToken ct)
    {
        var validation = ValidateAmount(request.Type, request.Amount);
        if (validation is not null) return validation;
        if (request.ValidToUtc <= request.ValidFromUtc)
        {
            return new CouponOpResult(CouponOpStatus.Validation, "invalid_window", "ValidToUtc must be greater than ValidFromUtc.");
        }
        if (!await _db.Campaigns.AnyAsync(c => c.Id == request.CampaignId, ct))
        {
            return new CouponOpResult(CouponOpStatus.NotFound, "campaign_not_found");
        }
        var code = request.Code.Trim();
        if (await _db.Coupons.AnyAsync(c => c.Code == code, ct))
        {
            return new CouponOpResult(CouponOpStatus.Conflict, "code_taken", "A coupon with that code already exists.");
        }

        var nowUtc = DateTime.UtcNow;
        var coupon = new Coupon
        {
            Code = code,
            Type = request.Type,
            Amount = request.Amount,
            CampaignId = request.CampaignId,
            PerVisitorPurchaseLimit = request.PerVisitorPurchaseLimit,
            VisitorWhitelistJson = SerializeList(request.Whitelist),
            VisitorBlacklistJson = SerializeList(request.Blacklist),
            ValidFromUtc = ToUtc(request.ValidFromUtc),
            ValidToUtc = ToUtc(request.ValidToUtc),
            Active = request.Active,
            CreatedAtUtc = nowUtc,
            UpdatedAtUtc = nowUtc
        };

        _db.Coupons.Add(coupon);
        await _db.SaveChangesAsync(ct);
        await _versions.SnapshotAsync(EntityType, coupon.Id.ToString(), Serialize(coupon), actorId, "create", ct);
        return new CouponOpResult(CouponOpStatus.Success, Payload: Map(coupon, 0));
    }

    public async Task<CouponOpResult> UpdateAsync(Guid id, UpdateCouponRequest request, Guid? actorId, CancellationToken ct)
    {
        var validation = ValidateAmount(request.Type, request.Amount);
        if (validation is not null) return validation;
        if (request.ValidToUtc <= request.ValidFromUtc)
        {
            return new CouponOpResult(CouponOpStatus.Validation, "invalid_window", "ValidToUtc must be greater than ValidFromUtc.");
        }

        var coupon = await _db.Coupons.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (coupon is null)
        {
            return new CouponOpResult(CouponOpStatus.NotFound, "coupon_not_found");
        }

        coupon.Type = request.Type;
        coupon.Amount = request.Amount;
        coupon.PerVisitorPurchaseLimit = request.PerVisitorPurchaseLimit;
        coupon.VisitorWhitelistJson = SerializeList(request.Whitelist);
        coupon.VisitorBlacklistJson = SerializeList(request.Blacklist);
        coupon.ValidFromUtc = ToUtc(request.ValidFromUtc);
        coupon.ValidToUtc = ToUtc(request.ValidToUtc);
        coupon.Active = request.Active;
        coupon.UpdatedAtUtc = DateTime.UtcNow;

        await _db.SaveChangesAsync(ct);
        await _versions.SnapshotAsync(EntityType, coupon.Id.ToString(), Serialize(coupon), actorId, "update", ct);

        var redemptions = await _db.CouponRedemptions.CountAsync(r => r.CouponId == coupon.Id, ct);
        return new CouponOpResult(CouponOpStatus.Success, Payload: Map(coupon, redemptions));
    }

    public async Task<CouponOpResult> DeleteAsync(Guid id, Guid? actorId, CancellationToken ct)
    {
        var coupon = await _db.Coupons.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (coupon is null)
        {
            return new CouponOpResult(CouponOpStatus.NotFound, "coupon_not_found");
        }
        var snapshot = Serialize(coupon);
        _db.Coupons.Remove(coupon);
        await _db.SaveChangesAsync(ct);
        await _versions.SnapshotAsync(EntityType, id.ToString(), snapshot, actorId, "delete", ct);
        return new CouponOpResult(CouponOpStatus.Success);
    }

    public async Task<CouponRedeemResponse> RedeemAsync(string code, CouponRedeemRequest request, CancellationToken ct)
    {
        var nowUtc = DateTime.UtcNow;
        var visitorId = request.VisitorId?.Trim() ?? string.Empty;

        var eligibility = await _eligibility.EvaluateAsync(code, visitorId, nowUtc, ct);
        if (eligibility.Reason != EligibilityReason.Eligible)
        {
            return new CouponRedeemResponse
            {
                Success = false,
                Reason = eligibility.Reason.ToString(),
                Code = code,
                CouponId = eligibility.Coupon?.Id,
                CampaignId = eligibility.Coupon?.CampaignId,
                CurrentVisitorRedemptionCount = eligibility.CurrentRedemptionCount,
                PerVisitorPurchaseLimit = eligibility.Coupon?.PerVisitorPurchaseLimit ?? 0
            };
        }

        var coupon = eligibility.Coupon!;
        var amount = _eligibility.CalculateDiscount(coupon, request.OrderSubtotalUsd);

        var redemption = new CouponRedemption
        {
            CouponId = coupon.Id,
            CampaignId = coupon.CampaignId,
            VisitorId = visitorId,
            RedeemedAtUtc = nowUtc,
            AmountAppliedUsd = amount
        };
        _db.CouponRedemptions.Add(redemption);
        await _db.SaveChangesAsync(ct);

        return new CouponRedeemResponse
        {
            Success = true,
            Reason = EligibilityReason.Eligible.ToString(),
            Code = coupon.Code,
            CouponId = coupon.Id,
            CampaignId = coupon.CampaignId,
            RedemptionId = redemption.Id,
            AmountAppliedUsd = amount,
            CurrentVisitorRedemptionCount = eligibility.CurrentRedemptionCount + 1,
            PerVisitorPurchaseLimit = coupon.PerVisitorPurchaseLimit
        };
    }

    private static CouponOpResult? ValidateAmount(CouponType type, decimal amount)
    {
        if (amount < 0)
        {
            return new CouponOpResult(CouponOpStatus.Validation, "invalid_amount", "Amount must be non-negative.");
        }
        if (type == CouponType.PercentOff && amount > 100)
        {
            return new CouponOpResult(CouponOpStatus.Validation, "invalid_amount", "PercentOff amount must be <= 100.");
        }
        return null;
    }

    private static string? SerializeList(List<string>? items)
    {
        if (items is null || items.Count == 0) return null;
        var trimmed = items
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Select(s => s.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        return trimmed.Count == 0 ? null : JsonSerializer.Serialize(trimmed);
    }

    internal static CouponResponse Map(Coupon c, int redemptionCount) => new()
    {
        Id = c.Id,
        Code = c.Code,
        Type = c.Type,
        Amount = c.Amount,
        CampaignId = c.CampaignId,
        PerVisitorPurchaseLimit = c.PerVisitorPurchaseLimit,
        Whitelist = ParseList(c.VisitorWhitelistJson),
        Blacklist = ParseList(c.VisitorBlacklistJson),
        ValidFromUtc = c.ValidFromUtc,
        ValidToUtc = c.ValidToUtc,
        Active = c.Active,
        CreatedAtUtc = c.CreatedAtUtc,
        UpdatedAtUtc = c.UpdatedAtUtc,
        RedemptionCount = redemptionCount
    };

    internal static List<string> ParseList(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new List<string>();
        try
        {
            return JsonSerializer.Deserialize<List<string>>(json) ?? new List<string>();
        }
        catch (JsonException)
        {
            return new List<string>();
        }
    }

    internal static string Serialize(Coupon c) => JsonSerializer.Serialize(new
    {
        c.Id,
        c.Code,
        Type = c.Type.ToString(),
        c.Amount,
        c.CampaignId,
        c.PerVisitorPurchaseLimit,
        Whitelist = ParseList(c.VisitorWhitelistJson),
        Blacklist = ParseList(c.VisitorBlacklistJson),
        c.ValidFromUtc,
        c.ValidToUtc,
        c.Active
    });

    private static DateTime ToUtc(DateTime input) => input.Kind switch
    {
        DateTimeKind.Utc => input,
        DateTimeKind.Local => input.ToUniversalTime(),
        _ => DateTime.SpecifyKind(input, DateTimeKind.Utc)
    };
}
