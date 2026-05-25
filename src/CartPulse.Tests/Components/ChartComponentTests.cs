using Bunit;
using CartPulse.Client.Components.Charts;
using CartPulse.Shared.Dtos.Dashboard;
using CartPulse.Shared.Enums;
using Xunit;

namespace CartPulse.Tests.Components;

public class ChartComponentTests
{
    [Fact]
    public void TopAbandonedChart_RendersBars()
    {
        using var ctx = new TestContext();
        var items = new List<TopAbandonedItem>
        {
            new() { Sku = "X", Name = "X", Category = "c", PriceUsd = 1m, AbandonmentRate = 0.5m },
            new() { Sku = "Y", Name = "Y", Category = "c", PriceUsd = 1m, AbandonmentRate = 0.25m },
        };
        var cut = ctx.RenderComponent<TopAbandonedChart>(p => p.Add(c => c.Items, items));
        var rects = cut.FindAll("rect.cp-svg-bar-danger");
        Assert.Equal(2, rects.Count);
    }

    [Fact]
    public void HourlyHeatmap_RendersTwentyFourCells()
    {
        using var ctx = new TestContext();
        var data = new HeatmapResponse
        {
            Date = "2024-01-01",
            Timezone = "UTC",
            TotalSessions = 5,
            Buckets = Enumerable.Range(0, 24).Select(h => new HeatmapBucket { Hour = h, SessionCount = h }).ToList(),
        };
        var cut = ctx.RenderComponent<HourlyHeatmap>(p => p.Add(c => c.Data, data));
        Assert.Equal(24, cut.FindAll("rect").Count);
    }

    [Fact]
    public void FunnelChart_RendersFiveStageRows()
    {
        using var ctx = new TestContext();
        var data = new FunnelResponse
        {
            TotalSessions = 5,
            Stages = new List<FunnelStageCount>
            {
                new() { Stage = FunnelStage.Browse, StageName = "Browse", Count = 5 },
                new() { Stage = FunnelStage.ProductView, StageName = "ProductView", Count = 3 },
                new() { Stage = FunnelStage.AddToCart, StageName = "AddToCart", Count = 2 },
                new() { Stage = FunnelStage.Checkout, StageName = "Checkout", Count = 1 },
                new() { Stage = FunnelStage.CheckoutComplete, StageName = "CheckoutComplete", Count = 1 },
            }
        };
        var cut = ctx.RenderComponent<FunnelChart>(p => p.Add(c => c.Data, data));
        Assert.Equal(5, cut.FindAll("rect.cp-svg-bar-primary").Count);
    }
}
