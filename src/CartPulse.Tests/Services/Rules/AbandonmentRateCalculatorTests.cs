using CartPulse.Api.Services.Rules;
using Xunit;

namespace CartPulse.Tests.Services.Rules;

public class AbandonmentRateCalculatorHelperTests
{
    [Fact]
    public void ExtractSkus_FindsKnownSegments()
    {
        var known = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "SKU-1", "SKU-2" };
        var skus = AbandonmentRateCalculator.ExtractSkus(
            new[] { "/product/SKU-1", "/category/x", "/items/SKU-2/details" }, known);
        Assert.Contains("SKU-1", skus);
        Assert.Contains("SKU-2", skus);
        Assert.Equal(2, skus.Count);
    }

    [Fact]
    public void ExtractSkus_IgnoresUnknownAndEmpty()
    {
        var known = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "K" };
        var skus = AbandonmentRateCalculator.ExtractSkus(new[] { "", "/", "/foo/bar" }, known);
        Assert.Empty(skus);
    }
}
