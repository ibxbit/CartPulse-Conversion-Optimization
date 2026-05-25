using CartPulse.Api.Models;
using CartPulse.Api.Services.Dashboard;
using CartPulse.Api.Util;
using CartPulse.Shared.Enums;
using CartPulse.Tests.TestHelpers;
using Xunit;

namespace CartPulse.Tests.Services.Dashboard;

public class DashboardQueryServiceTests
{
    [Fact]
    public async Task TopAbandoned_OrdersByRate()
    {
        using var f = new DbFactory();
        await using var ctx = f.CreateContext();
        ctx.Products.AddRange(
            new Product { Sku = "A", Name = "A", Category = "x", AbandonmentRate = 0.10m },
            new Product { Sku = "B", Name = "B", Category = "x", AbandonmentRate = 0.50m },
            new Product { Sku = "C", Name = "C", Category = "x", AbandonmentRate = 0.30m });
        await ctx.SaveChangesAsync();

        var svc = new DashboardQueryService(ctx, new TimeFormatter(TestConfig.Build()), new RecentAbandonmentMetric(ctx));
        var rows = await svc.GetTopAbandonedAsync(2, default);
        Assert.Equal(2, rows.Count);
        Assert.Equal("B", rows[0].Sku);
        Assert.Equal("C", rows[1].Sku);
    }

    [Fact]
    public async Task TopAbandoned_DefaultsToTen_WhenNoLimitProvided()
    {
        using var f = new DbFactory();
        await using var ctx = f.CreateContext();
        // Seed 15 products with descending abandonment rates so we can detect
        // a pre-cap leak: a regression that allowed > 10 rows would return all 15.
        for (var i = 0; i < 15; i++)
        {
            ctx.Products.Add(new Product
            {
                Sku = $"SKU-{i:D2}",
                Name = $"P{i}",
                Category = "x",
                AbandonmentRate = (decimal)(15 - i) / 100m,
            });
        }
        await ctx.SaveChangesAsync();

        var svc = new DashboardQueryService(ctx, new TimeFormatter(TestConfig.Build()), new RecentAbandonmentMetric(ctx));
        var rows = await svc.GetTopAbandonedAsync(limit: null, default);

        Assert.Equal(10, rows.Count);
        Assert.Equal("SKU-00", rows[0].Sku);    // highest abandonment first
        Assert.Equal("SKU-09", rows[^1].Sku);   // 10th-highest is the cutoff
    }

    [Theory]
    [InlineData(11)]
    [InlineData(25)]
    [InlineData(100)]
    [InlineData(int.MaxValue)]
    public async Task TopAbandoned_ClampsToTen_WhenClientRequestsMore(int requested)
    {
        using var f = new DbFactory();
        await using var ctx = f.CreateContext();
        for (var i = 0; i < 20; i++)
        {
            ctx.Products.Add(new Product
            {
                Sku = $"SKU-{i:D2}",
                Name = $"P{i}",
                Category = "x",
                AbandonmentRate = (decimal)(20 - i) / 100m,
            });
        }
        await ctx.SaveChangesAsync();

        var svc = new DashboardQueryService(ctx, new TimeFormatter(TestConfig.Build()), new RecentAbandonmentMetric(ctx));
        var rows = await svc.GetTopAbandonedAsync(limit: requested, default);

        Assert.Equal(10, rows.Count);
    }

    [Fact]
    public void TopAbandoned_MaxLimit_IsExactlyTen()
    {
        // Contract guard — anyone bumping this constant breaks the dashboard
        // top-abandoned cap and the audit will flag it.
        Assert.Equal(10, IDashboardQueryService.MaxTopAbandonedLimit);
        Assert.Equal(10, IDashboardQueryService.DefaultTopAbandonedLimit);
    }

    [Fact]
    public async Task Funnel_ReturnsAllFiveStages()
    {
        using var f = new DbFactory();
        await using var ctx = f.CreateContext();
        ctx.Sessions.AddRange(
            new Session { VisitorId = "v1", TimestampUtc = DateTime.UtcNow, DeepestStageReached = FunnelStage.Browse, ExitPage = "/home" },
            new Session { VisitorId = "v2", TimestampUtc = DateTime.UtcNow, DeepestStageReached = FunnelStage.AddToCart, ExitPage = "/cart" });
        await ctx.SaveChangesAsync();

        var svc = new DashboardQueryService(ctx, new TimeFormatter(TestConfig.Build()), new RecentAbandonmentMetric(ctx));
        var resp = await svc.GetFunnelAsync(null, null, default);
        Assert.Equal(5, resp.Stages.Count);
        Assert.Equal(2, resp.TotalSessions);
    }
}
