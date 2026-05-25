using System.ComponentModel.DataAnnotations;

namespace CartPulse.Shared.Dtos.Products;

public class CreateProductRequest
{
    [Required, MaxLength(64)]
    public string Sku { get; set; } = string.Empty;

    [Required, MaxLength(256)]
    public string Name { get; set; } = string.Empty;

    [Required, MaxLength(128)]
    public string Category { get; set; } = string.Empty;

    [Range(0, double.MaxValue)]
    public decimal PriceUsd { get; set; }

    [Range(0, int.MaxValue)]
    public int StockQuantity { get; set; }

    [Range(0, 100)]
    public decimal MarginPercent { get; set; }
}
