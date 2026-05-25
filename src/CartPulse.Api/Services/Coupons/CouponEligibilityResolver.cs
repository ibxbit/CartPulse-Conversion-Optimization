using System.Text.Json;
using CartPulse.Api.Data;
using CartPulse.Api.Models;
using CartPulse.Shared.Enums;
using Microsoft.EntityFrameworkCore;

namespace CartPulse.Api.Services.Coupons;

public enum EligibilityReason
{
    Eligible = 0,
    CouponNotFound = 1,
    CouponInactive = 2,
    NotInValidWindow = 3,
    Blacklisted = 4,
    NotWhitelisted = 5,
    LimitReached = 6,
    InvalidVisitor = 7
}

public sealed record EligibilityResult(
    EligibilityReason Reason,
    Coupon? Coupon = null,
    int CurrentRedemptionCount = 0);

public interface ICouponEligibilityResolver
{
    Task<EligibilityResult> EvaluateAsync(string code, string visitorId, DateTime nowUtc, CancellationToken ct);
    decimal CalculateDiscount(Coupon coupon, decimal orderSubtotalUsd);
    IReadOnlyList<string> ParseList(string? json);
}

public sealed class CouponEligibilityResolver : ICouponEligibilityResolver
{
    private readonly AppDbContext _db;

    public CouponEligibilityResolver(AppDbContext db)
    {
        _db = db;
    }

    public async Task<EligibilityResult> EvaluateAsync(string code, string visitorId, DateTime nowUtc, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(visitorId))
        {
            return new EligibilityResult(EligibilityReason.InvalidVisitor);
        }

        var coupon = await _db.Coupons.FirstOrDefaultAsync(c => c.Code == code, ct);
        if (coupon is null)
        {
            return new EligibilityResult(EligibilityReason.CouponNotFound);
        }
        if (!coupon.Active)
        {
            return new EligibilityResult(EligibilityReason.CouponInactive, coupon);
        }
        if (nowUtc < coupon.ValidFromUtc || nowUtc > coupon.ValidToUtc)
        {
            return new EligibilityResult(EligibilityReason.NotInValidWindow, coupon);
        }

        // Blacklist evaluated first; overrides whitelist (questions.md #8).
        var blacklist = ParseList(coupon.VisitorBlacklistJson);
        if (Contains(blacklist, visitorId))
        {
            return new EligibilityResult(EligibilityReason.Blacklisted, coupon);
        }

        var whitelist = ParseList(coupon.VisitorWhitelistJson);
        if (whitelist.Count > 0 && !Contains(whitelist, visitorId))
        {
            return new EligibilityResult(EligibilityReason.NotWhitelisted, coupon);
        }

        // Per-visitor limit enforced per campaign (questions.md #9).
        var existingForCampaign = await _db.CouponRedemptions
            .CountAsync(r => r.CampaignId == coupon.CampaignId && r.VisitorId == visitorId, ct);

        if (coupon.PerVisitorPurchaseLimit > 0 && existingForCampaign >= coupon.PerVisitorPurchaseLimit)
        {
            return new EligibilityResult(EligibilityReason.LimitReached, coupon, existingForCampaign);
        }

        return new EligibilityResult(EligibilityReason.Eligible, coupon, existingForCampaign);
    }

    public decimal CalculateDiscount(Coupon coupon, decimal orderSubtotalUsd)
    {
        if (orderSubtotalUsd <= 0) return 0m;

        var raw = coupon.Type switch
        {
            CouponType.DollarOff => coupon.Amount,
            CouponType.PercentOff => Math.Round(orderSubtotalUsd * (coupon.Amount / 100m), 2, MidpointRounding.AwayFromZero),
            _ => 0m
        };

        return raw < 0 ? 0m : Math.Min(raw, orderSubtotalUsd);
    }

    public IReadOnlyList<string> ParseList(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return Array.Empty<string>();
        try
        {
            var list = JsonSerializer.Deserialize<List<string>>(json);
            return list ?? new List<string>();
        }
        catch (JsonException)
        {
            return Array.Empty<string>();
        }
    }

    private static bool Contains(IReadOnlyList<string> list, string visitorId)
    {
        for (var i = 0; i < list.Count; i++)
        {
            if (string.Equals(list[i], visitorId, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        return false;
    }
}
