using System.ComponentModel.DataAnnotations;

namespace CartPulse.Shared.Dtos.Merchandising;

public class FlashSaleResponse
{
    public Guid Id { get; set; }
    public Guid CampaignId { get; set; }
    public Guid ProductId { get; set; }
    public string ProductSku { get; set; } = string.Empty;
    public int ReservedStockQuantity { get; set; }
    public decimal SalePriceUsd { get; set; }
    public DateTime StartUtc { get; set; }
    public DateTime EndUtc { get; set; }
    public DateTime CreatedAtUtc { get; set; }
}

public class CreateFlashSaleRequest
{
    [Required] public Guid CampaignId { get; set; }
    [Required] public Guid ProductId { get; set; }
    [Range(1, int.MaxValue)] public int ReservedStockQuantity { get; set; }
    [Range(0, double.MaxValue)] public decimal SalePriceUsd { get; set; }
    [Required] public DateTime StartUtc { get; set; }
    [Required] public DateTime EndUtc { get; set; }
}

public class UpdateFlashSaleRequest
{
    [Range(0, int.MaxValue)] public int ReservedStockQuantity { get; set; }
    [Range(0, double.MaxValue)] public decimal SalePriceUsd { get; set; }
    [Required] public DateTime StartUtc { get; set; }
    [Required] public DateTime EndUtc { get; set; }
}
