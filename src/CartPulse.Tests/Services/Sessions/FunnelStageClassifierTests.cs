using CartPulse.Api.Services.Sessions;
using CartPulse.Shared.Enums;
using Xunit;

namespace CartPulse.Tests.Services.Sessions;

public class FunnelStageClassifierTests
{
    [Theory]
    [InlineData("/home", FunnelStage.Browse)]
    [InlineData("/category/electronics", FunnelStage.Browse)]
    [InlineData("/product/sku-1", FunnelStage.ProductView)]
    [InlineData("/cart", FunnelStage.AddToCart)]
    [InlineData("/checkout/shipping", FunnelStage.Checkout)]
    [InlineData("/confirmation", FunnelStage.CheckoutComplete)]
    [InlineData("/unknown", FunnelStage.Browse)]
    public void ClassifyPage_KnownPaths(string path, FunnelStage expected)
    {
        var c = new FunnelStageClassifier();
        Assert.Equal(expected, c.ClassifyPage(path));
    }

    [Fact]
    public void ClassifyDeepest_PreservesMaxStage()
    {
        var c = new FunnelStageClassifier();
        var pages = new[] { "/home", "/product/x", "/cart" };
        Assert.Equal(FunnelStage.AddToCart, c.ClassifyDeepest(pages, 0, "/cart"));
    }

    [Fact]
    public void ClassifyDeepest_AddToCartFloorWhenAdditionsPositive()
    {
        var c = new FunnelStageClassifier();
        Assert.Equal(FunnelStage.AddToCart, c.ClassifyDeepest(new[] { "/home" }, cartAdditions: 1, "/home"));
    }

    [Fact]
    public void ClassifyPage_HandlesNullSafely()
    {
        var c = new FunnelStageClassifier();
        Assert.Equal(FunnelStage.Browse, c.ClassifyPage(null));
    }
}
