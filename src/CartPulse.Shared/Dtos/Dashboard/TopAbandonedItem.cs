namespace CartPulse.Shared.Dtos.Dashboard;

public class TopAbandonedItem
{
    public Guid ProductId { get; set; }
    public string Sku { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public decimal PriceUsd { get; set; }
    public decimal AbandonmentRate { get; set; }
}
