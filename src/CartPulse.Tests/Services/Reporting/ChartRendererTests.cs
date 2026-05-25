using CartPulse.Api.Models;
using CartPulse.Api.Services.Reporting;
using CartPulse.Shared.Dtos.Reports;
using CartPulse.Shared.Enums;
using CartPulse.Tests.TestHelpers;
using Xunit;

namespace CartPulse.Tests.Services.Reporting;

public class ChartRendererTests
{
    [Fact]
    public async Task Generate_ProducesAtLeastTheBaseChartSet()
    {
        using var f = new DbFactory();
        await using var ctx = f.CreateContext();
        var renderer = new ChartRenderer(ctx);

        var charts = await renderer.GenerateAsync(
            new ReportExportRequest
            {
                From = DateTime.UtcNow.AddDays(-7),
                To = DateTime.UtcNow,
                AbandonmentType = AbandonmentCategory.PriceSensitivity,
            },
            DateTime.UtcNow.AddDays(-7),
            DateTime.UtcNow,
            default);

        // 6 fixed + 1 abandonment category + 0 per-product (no products) = 7
        Assert.Equal(7, charts.Count);
        Assert.Contains(charts, c => c.Title == "Checkout Funnel");
        Assert.Contains(charts, c => c.Title == "Top Abandoned Products");
    }

    [Fact]
    public async Task Generate_NoFilter_EnumeratesAllAbandonmentCategories()
    {
        using var f = new DbFactory();
        await using var ctx = f.CreateContext();
        var renderer = new ChartRenderer(ctx);

        var charts = await renderer.GenerateAsync(
            new ReportExportRequest
            {
                From = DateTime.UtcNow.AddDays(-7),
                To = DateTime.UtcNow,
            },
            DateTime.UtcNow.AddDays(-7),
            DateTime.UtcNow,
            default);

        // 6 fixed + 5 abandonment categories
        Assert.Equal(11, charts.Count);
    }
}
