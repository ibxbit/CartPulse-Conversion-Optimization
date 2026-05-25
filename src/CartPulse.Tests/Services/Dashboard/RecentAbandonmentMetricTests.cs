using CartPulse.Api.Services.Dashboard;
using CartPulse.Api.Services.Notifications;
using CartPulse.Api.Models;
using CartPulse.Shared.Enums;
using CartPulse.Tests.TestHelpers;
using Xunit;

namespace CartPulse.Tests.Services.Dashboard;

/// <summary>
/// Pins the metric the reviewer's feedback flagged ("notification said 80% but
/// dashboard showed 0"). The fix is structural: the alert scanner and the
/// dashboard now both read from <see cref="RecentAbandonmentMetric"/>, so the
/// number is computed once. These tests defend that contract.
/// </summary>
public class RecentAbandonmentMetricTests
{
    [Fact]
    public async Task EmptyDb_ReturnsZeroSamplesAndZeroRate()
    {
        using var f = new DbFactory();
        await using var ctx = f.CreateContext();

        var snap = await new RecentAbandonmentMetric(ctx).ComputeAsync(60, default);

        Assert.Equal(0, snap.Samples);
        Assert.Equal(0, snap.Abandoned);
        Assert.Equal(0m, snap.Rate);
        Assert.Equal(0m, snap.RatePercent);
    }

    [Fact]
    public async Task EightOfTenAbandoned_ReturnsEightyPercent()
    {
        using var f = new DbFactory();
        await using var ctx = f.CreateContext();

        var nowUtc = DateTime.UtcNow;
        // 8 abandoned (not at CheckoutComplete) + 2 completed = 80%.
        for (var i = 0; i < 8; i++)
        {
            ctx.Sessions.Add(new Session
            {
                VisitorId = $"v-abandon-{i}",
                TimestampUtc = nowUtc.AddMinutes(-5),
                DeepestStageReached = FunnelStage.AddToCart,
                ExitPage = "/cart"
            });
        }
        for (var i = 0; i < 2; i++)
        {
            ctx.Sessions.Add(new Session
            {
                VisitorId = $"v-complete-{i}",
                TimestampUtc = nowUtc.AddMinutes(-5),
                DeepestStageReached = FunnelStage.CheckoutComplete,
                ExitPage = "/thank-you"
            });
        }
        await ctx.SaveChangesAsync();

        var snap = await new RecentAbandonmentMetric(ctx).ComputeAsync(60, default);

        Assert.Equal(10, snap.Samples);
        Assert.Equal(8, snap.Abandoned);
        Assert.Equal(2, snap.Completed);
        Assert.Equal(80.0m, snap.RatePercent);
    }

    [Fact]
    public async Task SessionsOutsideWindow_AreExcluded()
    {
        using var f = new DbFactory();
        await using var ctx = f.CreateContext();
        var nowUtc = DateTime.UtcNow;

        // Inside the 60-minute window — abandoned.
        ctx.Sessions.Add(new Session
        {
            VisitorId = "recent",
            TimestampUtc = nowUtc.AddMinutes(-10),
            DeepestStageReached = FunnelStage.AddToCart,
            ExitPage = "/cart"
        });
        // Outside the window — must be excluded entirely.
        ctx.Sessions.Add(new Session
        {
            VisitorId = "old",
            TimestampUtc = nowUtc.AddMinutes(-120),
            DeepestStageReached = FunnelStage.AddToCart,
            ExitPage = "/cart"
        });
        await ctx.SaveChangesAsync();

        var snap = await new RecentAbandonmentMetric(ctx).ComputeAsync(60, default);

        Assert.Equal(1, snap.Samples);
        Assert.Equal(1, snap.Abandoned);
    }

    [Fact]
    public async Task DashboardEndpoint_ReportsSamePercentAsAlertWouldEmit()
    {
        // The fix's structural guarantee: the AlertScanner uses the same
        // metric service the dashboard calls. Therefore, given identical
        // data + window, the dashboard's RatePercent must exactly equal what
        // the alert title would contain ("Cart abandonment spike: X% in last
        // hour").
        using var f = new DbFactory();
        await using var ctx = f.CreateContext();
        var nowUtc = DateTime.UtcNow;
        for (var i = 0; i < 7; i++)
        {
            ctx.Sessions.Add(new Session
            {
                VisitorId = $"v-a-{i}",
                TimestampUtc = nowUtc.AddMinutes(-15),
                DeepestStageReached = FunnelStage.AddToCart,
                ExitPage = "/cart"
            });
        }
        for (var i = 0; i < 3; i++)
        {
            ctx.Sessions.Add(new Session
            {
                VisitorId = $"v-c-{i}",
                TimestampUtc = nowUtc.AddMinutes(-15),
                DeepestStageReached = FunnelStage.CheckoutComplete,
                ExitPage = "/thank-you"
            });
        }
        await ctx.SaveChangesAsync();

        var metric = new RecentAbandonmentMetric(ctx);
        var svc = new DashboardQueryService(ctx, new CartPulse.Api.Util.TimeFormatter(TestConfig.Build()), metric);

        var dashboardResp = await svc.GetRecentAbandonmentAsync(60, default);
        var alertSnap = await metric.ComputeAsync(60, default);

        Assert.Equal(alertSnap.RatePercent, dashboardResp.RatePercent);
        Assert.Equal(alertSnap.Samples, dashboardResp.Samples);
        Assert.Equal(alertSnap.Abandoned, dashboardResp.Abandoned);

        // Threshold is exposed so the UI can render a banner; ensure it
        // mirrors the AlertScanner constant the notification fires on.
        var expectedThresholdPct = Math.Round(IAlertScanner.AbandonmentSpikeThreshold * 100m, 1);
        Assert.Equal(expectedThresholdPct, dashboardResp.AlertThresholdPercent);
        Assert.Equal(IAlertScanner.AbandonmentSpikeMinSamples, dashboardResp.AlertMinSamples);
    }
}
