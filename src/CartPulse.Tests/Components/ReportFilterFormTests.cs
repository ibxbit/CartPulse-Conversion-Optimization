using Bunit;
using CartPulse.Client.Components;
using CartPulse.Shared.Dtos.Reports;
using CartPulse.Shared.Enums;
using Microsoft.AspNetCore.Components;
using Xunit;

namespace CartPulse.Tests.Components;

/// <summary>
/// Focused unit-level coverage for the report filter form. Exercises both
/// the valid-submit path (event callback fires) and the two validation
/// failure paths (inverted range + over-cap range), which is the form's
/// most security-relevant behavior because they keep the client from
/// generating PDF exports that would be rejected server-side.
/// </summary>
public class ReportFilterFormTests
{
    [Fact]
    public void RendersDefaultFilter_WithSubmitButton()
    {
        using var ctx = new TestContext();

        var cut = ctx.RenderComponent<ReportFilterForm>();

        var submit = cut.Find("button[type=submit]");
        Assert.NotNull(submit);
        Assert.Contains("Export PDF", submit.TextContent);
    }

    [Fact]
    public void Renders_AllAbandonmentCategories_AsOptions()
    {
        using var ctx = new TestContext();
        var cut = ctx.RenderComponent<ReportFilterForm>();

        var options = cut.FindAll("select option");
        // 1 "All" entry + one per AbandonmentCategory enum value.
        Assert.Equal(System.Enum.GetValues<AbandonmentCategory>().Length + 1, options.Count);
        Assert.Contains(options, o => o.TextContent == "All");
    }

    [Fact]
    public void Submit_WithInvertedRange_FlagsValidationError_AndDoesNotInvokeCallback()
    {
        using var ctx = new TestContext();
        var filter = new ReportExportRequest
        {
            From = new System.DateTime(2026, 1, 31),
            To = new System.DateTime(2026, 1, 1),
        };
        var firedRef = new bool[1];
        var cut = ctx.RenderComponent<ReportFilterForm>(p =>
        {
            p.Add(c => c.Filter, filter);
            p.Add(c => c.OnSubmit, EventCallback.Factory.Create<ReportExportRequest>(
                this, _ => { firedRef[0] = true; }));
        });

        cut.Find("form").Submit();

        Assert.Contains("must be after", cut.Markup);
        Assert.False(firedRef[0]);
    }

    [Fact]
    public void Submit_WithRangeOver90Days_FlagsCapErrorAndSkipsCallback()
    {
        using var ctx = new TestContext();
        var filter = new ReportExportRequest
        {
            From = new System.DateTime(2026, 1, 1),
            To = new System.DateTime(2026, 6, 1), // > 90 days
        };
        var firedRef = new bool[1];
        var cut = ctx.RenderComponent<ReportFilterForm>(p =>
        {
            p.Add(c => c.Filter, filter);
            p.Add(c => c.OnSubmit, EventCallback.Factory.Create<ReportExportRequest>(
                this, _ => { firedRef[0] = true; }));
        });

        cut.Find("form").Submit();

        Assert.Contains("exceeds the 90", cut.Markup);
        Assert.False(firedRef[0]);
    }

    [Fact]
    public void Submit_WithValidRange_InvokesOnSubmitWithFilter()
    {
        using var ctx = new TestContext();
        var capturedRef = new ReportExportRequest?[1];
        var filter = new ReportExportRequest
        {
            From = new System.DateTime(2026, 1, 1),
            To = new System.DateTime(2026, 1, 8),
            ProductCategory = "Widgets",
            AbandonmentType = AbandonmentCategory.PriceSensitivity,
        };
        var cut = ctx.RenderComponent<ReportFilterForm>(p =>
        {
            p.Add(c => c.Filter, filter);
            p.Add(c => c.OnSubmit, EventCallback.Factory.Create<ReportExportRequest>(
                this, r => { capturedRef[0] = r; }));
        });

        cut.Find("form").Submit();

        Assert.NotNull(capturedRef[0]);
        Assert.Equal("Widgets", capturedRef[0]!.ProductCategory);
        Assert.Equal(AbandonmentCategory.PriceSensitivity, capturedRef[0]!.AbandonmentType);
    }

    [Fact]
    public void BusyFlag_DisablesSubmitButton()
    {
        using var ctx = new TestContext();
        var cut = ctx.RenderComponent<ReportFilterForm>(p => p.Add(c => c.Busy, true));

        var submit = cut.Find("button[type=submit]");
        Assert.True(submit.HasAttribute("disabled"));
        Assert.Contains("Working", submit.TextContent);
    }
}
