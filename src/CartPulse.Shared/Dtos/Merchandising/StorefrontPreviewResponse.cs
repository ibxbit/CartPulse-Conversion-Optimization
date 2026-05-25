namespace CartPulse.Shared.Dtos.Merchandising;

public class StorefrontSlotItem
{
    public string SlotKey { get; set; } = string.Empty;
    public int Position { get; set; }
    public Guid? ProductId { get; set; }
    public string? ProductSku { get; set; }
    public string? ProductName { get; set; }
    public decimal? PriceUsd { get; set; }
}

public class StorefrontAdItem
{
    public string PlacementKey { get; set; } = string.Empty;
    public string? Creative { get; set; }
    public string? TargetUrl { get; set; }
}

public class StorefrontFlashSaleItem
{
    public Guid ProductId { get; set; }
    public string ProductSku { get; set; } = string.Empty;
    public string ProductName { get; set; } = string.Empty;
    public int ReservedStockQuantity { get; set; }
    public decimal SalePriceUsd { get; set; }
    public DateTime EndUtc { get; set; }
}

public class StorefrontFeaturedProduct
{
    public Guid ProductId { get; set; }
    public string Sku { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public decimal PriceUsd { get; set; }
    public int SortPriority { get; set; }
    public string SortDirection { get; set; } = "Asc";
}

public class StorefrontPreviewResponse
{
    public string Channel { get; set; } = string.Empty;
    public DateTime GeneratedAtUtc { get; set; }
    public List<StorefrontSlotItem> Slots { get; set; } = new();
    public List<StorefrontAdItem> Ads { get; set; } = new();
    public List<StorefrontFlashSaleItem> ActiveFlashSales { get; set; } = new();
    public List<StorefrontFeaturedProduct> FeaturedProducts { get; set; } = new();
}
