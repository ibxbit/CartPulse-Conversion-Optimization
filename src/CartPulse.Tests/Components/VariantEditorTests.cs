using Bunit;
using CartPulse.Client.Components;
using CartPulse.Shared.Dtos.Interventions;
using Xunit;

namespace CartPulse.Tests.Components;

public class VariantEditorTests
{
    [Fact]
    public void RendersTotalWeightAndRows()
    {
        using var ctx = new TestContext();
        var variants = new List<InterventionVariantInput>
        {
            new() { VariantTag = "A", WeightPercent = 50 },
            new() { VariantTag = "B", WeightPercent = 50 },
        };
        var cut = ctx.RenderComponent<VariantEditor>(p =>
        {
            p.Add(e => e.Variants, variants);
        });
        Assert.Contains("100%", cut.Markup);
        Assert.Equal(2, cut.FindAll("tbody tr").Count);
    }

    [Fact]
    public void EmptyState_ShowsHelperText()
    {
        using var ctx = new TestContext();
        var cut = ctx.RenderComponent<VariantEditor>(p => p.Add(e => e.Variants, new List<InterventionVariantInput>()));
        Assert.Contains("No variants", cut.Markup);
    }

    [Fact]
    public void OverWeight_FlagsError()
    {
        using var ctx = new TestContext();
        var variants = new List<InterventionVariantInput>
        {
            new() { VariantTag = "A", WeightPercent = 70 },
            new() { VariantTag = "B", WeightPercent = 60 },
        };
        var cut = ctx.RenderComponent<VariantEditor>(p => p.Add(e => e.Variants, variants));
        Assert.Contains("exceeds 100", cut.Markup);
    }
}
