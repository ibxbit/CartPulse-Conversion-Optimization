using CartPulse.Shared.Enums;

namespace CartPulse.Api.Models;

public class Coupon
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Code { get; set; } = string.Empty;
    public CouponType Type { get; set; }
    public decimal Amount { get; set; }
    public Guid CampaignId { get; set; }
    public Campaign Campaign { get; set; } = null!;
    public int PerVisitorPurchaseLimit { get; set; } = 1;
    public string? VisitorWhitelistJson { get; set; }
    public string? VisitorBlacklistJson { get; set; }
    public DateTime ValidFromUtc { get; set; }
    public DateTime ValidToUtc { get; set; }
    public bool Active { get; set; } = true;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

    public ICollection<CouponRedemption> Redemptions { get; set; } = new List<CouponRedemption>();
}
