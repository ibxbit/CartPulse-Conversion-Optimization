using CartPulse.Shared.Enums;

namespace CartPulse.Api.Services.Sessions;

public interface IFunnelStageClassifier
{
    FunnelStage ClassifyPage(string? page);
    FunnelStage ClassifyDeepest(IEnumerable<string>? pages, int cartAdditions, string? exitPage);
}

public sealed class FunnelStageClassifier : IFunnelStageClassifier
{
    private static readonly IReadOnlyDictionary<string, FunnelStage> StageBySegment =
        new Dictionary<string, FunnelStage>(StringComparer.OrdinalIgnoreCase)
        {
            // Browse
            ["home"] = FunnelStage.Browse,
            ["index"] = FunnelStage.Browse,
            ["landing"] = FunnelStage.Browse,
            ["category"] = FunnelStage.Browse,
            ["categories"] = FunnelStage.Browse,
            ["browse"] = FunnelStage.Browse,
            ["search"] = FunnelStage.Browse,

            // ProductView
            ["product"] = FunnelStage.ProductView,
            ["products"] = FunnelStage.ProductView,
            ["pdp"] = FunnelStage.ProductView,
            ["p"] = FunnelStage.ProductView,
            ["item"] = FunnelStage.ProductView,

            // AddToCart
            ["cart"] = FunnelStage.AddToCart,
            ["bag"] = FunnelStage.AddToCart,
            ["basket"] = FunnelStage.AddToCart,

            // Checkout
            ["checkout"] = FunnelStage.Checkout,
            ["shipping"] = FunnelStage.Checkout,
            ["payment"] = FunnelStage.Checkout,
            ["billing"] = FunnelStage.Checkout,
            ["review"] = FunnelStage.Checkout,

            // CheckoutComplete
            ["complete"] = FunnelStage.CheckoutComplete,
            ["confirmation"] = FunnelStage.CheckoutComplete,
            ["order-confirmation"] = FunnelStage.CheckoutComplete,
            ["thank-you"] = FunnelStage.CheckoutComplete,
            ["thanks"] = FunnelStage.CheckoutComplete,
            ["success"] = FunnelStage.CheckoutComplete,
            ["receipt"] = FunnelStage.CheckoutComplete
        };

    public FunnelStage ClassifyPage(string? page)
    {
        if (string.IsNullOrWhiteSpace(page))
        {
            return FunnelStage.Browse;
        }

        var normalized = page.Trim();
        if (normalized.StartsWith("/", StringComparison.Ordinal))
        {
            normalized = normalized.Substring(1);
        }

        var firstSegment = normalized.Split(new[] { '/', '?', '#' }, 2, StringSplitOptions.RemoveEmptyEntries)
            .FirstOrDefault() ?? string.Empty;

        return StageBySegment.TryGetValue(firstSegment, out var stage)
            ? stage
            : FunnelStage.Browse;
    }

    public FunnelStage ClassifyDeepest(IEnumerable<string>? pages, int cartAdditions, string? exitPage)
    {
        var deepest = FunnelStage.Browse;

        if (pages is not null)
        {
            foreach (var p in pages)
            {
                var stage = ClassifyPage(p);
                if (stage > deepest) deepest = stage;
            }
        }

        if (cartAdditions > 0 && deepest < FunnelStage.AddToCart)
        {
            deepest = FunnelStage.AddToCart;
        }

        if (!string.IsNullOrWhiteSpace(exitPage))
        {
            var exitStage = ClassifyPage(exitPage);
            if (exitStage > deepest) deepest = exitStage;
        }

        return deepest;
    }
}
