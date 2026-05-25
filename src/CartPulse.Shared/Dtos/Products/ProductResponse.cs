namespace CartPulse.Shared.Dtos.Products;

public class ProductResponse
{
    public Guid Id { get; set; }
    public string Sku { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public decimal PriceUsd { get; set; }
    public int StockQuantity { get; set; }
    public decimal MarginPercent { get; set; }
    public decimal AbandonmentRate { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
}
