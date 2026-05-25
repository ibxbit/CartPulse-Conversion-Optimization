namespace CartPulse.Api.Models;

public class CouponRedemption
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CouponId { get; set; }
    public Coupon Coupon { get; set; } = null!;
    public Guid CampaignId { get; set; }
    public string VisitorId { get; set; } = string.Empty;
    public DateTime RedeemedAtUtc { get; set; } = DateTime.UtcNow;
    public decimal AmountAppliedUsd { get; set; }
}
