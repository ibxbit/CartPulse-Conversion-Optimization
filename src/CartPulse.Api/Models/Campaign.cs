namespace CartPulse.Api.Models;

public class Campaign
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public DateTime StartUtc { get; set; }
    public DateTime EndUtc { get; set; }
    public bool Active { get; set; } = true;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

    public ICollection<MerchandisingSlot> Slots { get; set; } = new List<MerchandisingSlot>();
    public ICollection<AdPlacement> AdPlacements { get; set; } = new List<AdPlacement>();
    public ICollection<FlashSale> FlashSales { get; set; } = new List<FlashSale>();
    public ICollection<Coupon> Coupons { get; set; } = new List<Coupon>();
}
