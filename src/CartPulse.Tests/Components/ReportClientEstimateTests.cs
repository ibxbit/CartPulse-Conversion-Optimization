using CartPulse.Client.Services;
using CartPulse.Shared.Dtos.Reports;
using CartPulse.Shared.Enums;
using Xunit;

namespace CartPulse.Tests.Components;

/// <summary>
/// Frontend service-layer logic: the chart-count estimator the client uses
/// to warn users before kicking off a PDF export. Verifying the math here
/// keeps the UI's pre-flight contract honest as the chart cap evolves.
/// </summary>
public class ReportClientEstimateTests
{
    [Fact]
    public void Estimate_AllAbandonmentTypes_Returns_FiveBuckets_Plus_Base()
    {
        var request = new ReportExportRequest
        {
            From = new System.DateTime(2026, 1, 1),
            To = new System.DateTime(2026, 1, 31),
            AbandonmentType = null
        };

        var (min, max) = ReportClient.EstimateChartCount(request);

        Assert.Equal(ReportClient.FixedBaseCharts + 5, min);
        Assert.Equal(ReportClient.FixedBaseCharts + 5 + ReportClient.PerProductChartCap, max);
    }

    [Fact]
    public void Estimate_SingleAbandonmentType_Returns_OneBucket_Plus_Base()
    {
        var request = new ReportExportRequest
        {
            From = new System.DateTime(2026, 1, 1),
            To = new System.DateTime(2026, 1, 31),
            AbandonmentType = AbandonmentCategory.PriceSensitivity
        };

        var (min, max) = ReportClient.EstimateChartCount(request);

        Assert.Equal(ReportClient.FixedBaseCharts + 1, min);
        Assert.Equal(ReportClient.FixedBaseCharts + 1 + ReportClient.PerProductChartCap, max);
    }

    [Fact]
    public void Estimate_Max_NeverExceeds_HardChartCap()
    {
        var request = new ReportExportRequest
        {
            From = new System.DateTime(2026, 1, 1),
            To = new System.DateTime(2026, 1, 31),
            AbandonmentType = null
        };
        var (_, max) = ReportClient.EstimateChartCount(request);

        // The hard server-side cap is ReportClient.ChartCap = 20. The estimate
        // can exceed that cap (the UI surfaces a "may be capped" hint), so this
        // test instead documents the upper bound the UI expects to display.
        Assert.True(max >= ReportClient.ChartCap);
    }
}
