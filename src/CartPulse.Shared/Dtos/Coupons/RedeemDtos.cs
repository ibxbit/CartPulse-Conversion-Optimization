using System.ComponentModel.DataAnnotations;

namespace CartPulse.Shared.Dtos.Coupons;

public class CouponRedeemRequest
{
    [Required, MaxLength(128)]
    public string VisitorId { get; set; } = string.Empty;

    [Range(0, double.MaxValue)]
    public decimal OrderSubtotalUsd { get; set; }
}

public class CouponRedeemResponse
{
    public bool Success { get; set; }
    public string? Reason { get; set; }
    public string? Code { get; set; }
    public Guid? CouponId { get; set; }
    public Guid? CampaignId { get; set; }
    public Guid? RedemptionId { get; set; }
    public decimal AmountAppliedUsd { get; set; }
    public int CurrentVisitorRedemptionCount { get; set; }
    public int PerVisitorPurchaseLimit { get; set; }
}
