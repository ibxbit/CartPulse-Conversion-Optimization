using System.Collections.Generic;
using System.Linq;
using Bunit;
using CartPulse.Client.Components.Charts;
using CartPulse.Shared.Dtos.Dashboard;
using CartPulse.Shared.Enums;
using Xunit;

namespace CartPulse.Tests.Components;

/// <summary>
/// Edge-case render coverage for the dashboard chart components — empty
/// data, truncation, and bucket alignment. Distinct from the basic
/// happy-path tests so failures point at one specific behavior.
/// </summary>
public class ChartEdgeCaseTests
{
    [Fact]
    public void TopAbandonedChart_EmptyInput_ShowsEmptyState()
    {
        using var ctx = new TestContext();
        var cut = ctx.RenderComponent<TopAbandonedChart>(p =>
            p.Add(c => c.Items, new List<TopAbandonedItem>()));

        Assert.Contains("No products with computed abandonment rates yet.", cut.Markup);
        Assert.Empty(cut.FindAll("rect.cp-svg-bar-danger"));
    }

    [Fact]
    public void TopAbandonedChart_LongSku_IsTruncated()
    {
        using var ctx = new TestContext();
        var sku = new string('X', 50);
        var items = new List<TopAbandonedItem>
        {
            new() { Sku = sku, Name = "long", Category = "c", PriceUsd = 1m, AbandonmentRate = 0.5m }
        };

        var cut = ctx.RenderComponent<TopAbandonedChart>(p => p.Add(c => c.Items, items));

        // Truncation marker should appear and the full untruncated SKU must NOT.
        Assert.Contains("…", cut.Markup);
        Assert.DoesNotContain(sku, cut.Markup);
    }

    [Fact]
    public void HourlyHeatmap_RendersHourLabelsForEveryBucket()
    {
        using var ctx = new TestContext();
        var data = new HeatmapResponse
        {
            Date = "2026-05-01",
            Timezone = "UTC",
            TotalSessions = 240,
            Buckets = Enumerable.Range(0, 24)
                .Select(h => new HeatmapBucket { Hour = h, SessionCount = h * 10 })
                .ToList(),
        };

        var cut = ctx.RenderComponent<HourlyHeatmap>(p => p.Add(c => c.Data, data));

        Assert.Equal(24, cut.FindAll("rect").Count);
        Assert.Contains("2026-05-01", cut.Markup);
    }

    [Fact]
    public void HourlyHeatmap_NullData_ShowsEmptyState()
    {
        using var ctx = new TestContext();
        var cut = ctx.RenderComponent<HourlyHeatmap>(p => p.Add(c => c.Data, (HeatmapResponse?)null));

        Assert.Contains("No heatmap data.", cut.Markup);
        Assert.Empty(cut.FindAll("rect"));
    }

    [Fact]
    public void FunnelChart_NoStages_ShowsEmptyState()
    {
        using var ctx = new TestContext();
        var data = new FunnelResponse { TotalSessions = 0, Stages = new List<FunnelStageCount>() };
        var cut = ctx.RenderComponent<FunnelChart>(p => p.Add(c => c.Data, data));

        Assert.Contains("No funnel data.", cut.Markup);
        Assert.Empty(cut.FindAll("rect.cp-svg-bar-primary"));
    }

    [Fact]
    public void FunnelChart_RendersStageNamesForEachStage()
    {
        using var ctx = new TestContext();
        var data = new FunnelResponse
        {
            TotalSessions = 100,
            Stages = new List<FunnelStageCount>
            {
                new() { Stage = FunnelStage.Browse, StageName = "Browse", Count = 100 },
                new() { Stage = FunnelStage.ProductView, StageName = "ProductView", Count = 80 },
                new() { Stage = FunnelStage.AddToCart, StageName = "AddToCart", Count = 50 },
                new() { Stage = FunnelStage.Checkout, StageName = "Checkout", Count = 30 },
                new() { Stage = FunnelStage.CheckoutComplete, StageName = "CheckoutComplete", Count = 20 },
            }
        };

        var cut = ctx.RenderComponent<FunnelChart>(p => p.Add(c => c.Data, data));

        var markup = cut.Markup;
        Assert.Contains("Browse", markup);
        Assert.Contains("CheckoutComplete", markup);
        Assert.Equal(5, cut.FindAll("rect.cp-svg-bar-primary").Count);
    }
}
