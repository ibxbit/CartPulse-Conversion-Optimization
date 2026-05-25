using CartPulse.Api.Models;
using CartPulse.Api.Services.Coupons;
using CartPulse.Shared.Enums;
using CartPulse.Tests.TestHelpers;
using Xunit;

namespace CartPulse.Tests.Services.Coupons;

public class CouponEligibilityResolverTests
{
    [Fact]
    public async Task BlacklistOverridesWhitelist()
    {
        using var f = new DbFactory();
        await using var ctx = f.CreateContext();
        var campaign = new Campaign { Name = "c", StartUtc = DateTime.UtcNow.AddDays(-1), EndUtc = DateTime.UtcNow.AddDays(7), Active = true };
        ctx.Campaigns.Add(campaign);
        ctx.Coupons.Add(new Coupon
        {
            Code = "BL",
            Type = CouponType.PercentOff,
            Amount = 10,
            CampaignId = campaign.Id,
            Campaign = campaign,
            VisitorBlacklistJson = "[\"v1\"]",
            VisitorWhitelistJson = "[\"v1\"]",
            ValidFromUtc = DateTime.UtcNow.AddDays(-1),
            ValidToUtc = DateTime.UtcNow.AddDays(1),
            Active = true,
        });
        await ctx.SaveChangesAsync();

        var resolver = new CouponEligibilityResolver(ctx);
        var r = await resolver.EvaluateAsync("BL", "v1", DateTime.UtcNow, default);
        Assert.Equal(EligibilityReason.Blacklisted, r.Reason);
    }

    [Fact]
    public async Task LimitReached_AfterFirstRedemption()
    {
        using var f = new DbFactory();
        await using var ctx = f.CreateContext();
        var campaign = new Campaign { Name = "c", StartUtc = DateTime.UtcNow.AddDays(-1), EndUtc = DateTime.UtcNow.AddDays(7), Active = true };
        ctx.Campaigns.Add(campaign);
        var coupon = new Coupon
        {
            Code = "L1",
            Type = CouponType.DollarOff,
            Amount = 5,
            CampaignId = campaign.Id,
            Campaign = campaign,
            PerVisitorPurchaseLimit = 1,
            ValidFromUtc = DateTime.UtcNow.AddDays(-1),
            ValidToUtc = DateTime.UtcNow.AddDays(1),
            Active = true,
        };
        ctx.Coupons.Add(coupon);
        ctx.CouponRedemptions.Add(new CouponRedemption
        {
            Coupon = coupon,
            CampaignId = campaign.Id,
            VisitorId = "v",
            AmountAppliedUsd = 5,
        });
        await ctx.SaveChangesAsync();

        var resolver = new CouponEligibilityResolver(ctx);
        var r = await resolver.EvaluateAsync("L1", "v", DateTime.UtcNow, default);
        Assert.Equal(EligibilityReason.LimitReached, r.Reason);
    }

    [Fact]
    public void CalculateDiscount_PercentCappedAtSubtotal()
    {
        using var f = new DbFactory();
        var resolver = new CouponEligibilityResolver(f.CreateContext());
        var coupon = new Coupon { Type = CouponType.PercentOff, Amount = 200 };
        Assert.Equal(50m, resolver.CalculateDiscount(coupon, 50m));
    }

    [Fact]
    public void CalculateDiscount_DollarOff()
    {
        using var f = new DbFactory();
        var resolver = new CouponEligibilityResolver(f.CreateContext());
        var coupon = new Coupon { Type = CouponType.DollarOff, Amount = 5 };
        Assert.Equal(5m, resolver.CalculateDiscount(coupon, 50m));
    }
}
