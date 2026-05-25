using CartPulse.Api.Models;
using CartPulse.Api.Services.Interventions;
using Xunit;

namespace CartPulse.Tests.Services.Interventions;

public class VariantSelectorTests
{
    [Fact]
    public void Select_StickyForSameVisitor()
    {
        var sel = new VariantSelector();
        var iv = new Intervention
        {
            Id = Guid.NewGuid(),
            Variants = new List<InterventionVariant>
            {
                new() { Id = Guid.NewGuid(), VariantTag = "A", WeightPercent = 50 },
                new() { Id = Guid.NewGuid(), VariantTag = "B", WeightPercent = 50 },
            }
        };
        var first = sel.Select(iv, "vis-1");
        var second = sel.Select(iv, "vis-1");
        Assert.NotNull(first);
        Assert.Equal(first!.VariantTag, second!.VariantTag);
    }

    [Fact]
    public void Select_NullWhenNoVariants()
    {
        var sel = new VariantSelector();
        Assert.Null(sel.Select(new Intervention { Id = Guid.NewGuid() }, "vis"));
    }

    [Fact]
    public void Select_ReturnsNullForRemainderBucket()
    {
        var sel = new VariantSelector();
        var iv = new Intervention
        {
            Id = Guid.NewGuid(),
            Variants = new List<InterventionVariant>
            {
                new() { Id = Guid.NewGuid(), VariantTag = "A", WeightPercent = 1 },
            }
        };
        // Across many visitor ids most should land in the remainder.
        var nullCount = 0;
        for (int i = 0; i < 100; i++)
        {
            if (sel.Select(iv, $"vis-{i}") is null) nullCount++;
        }
        Assert.True(nullCount > 50);
    }
}
