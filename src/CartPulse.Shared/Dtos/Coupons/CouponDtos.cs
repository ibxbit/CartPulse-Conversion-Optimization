using System.ComponentModel.DataAnnotations;
using CartPulse.Shared.Enums;

namespace CartPulse.Shared.Dtos.Coupons;

public class CouponResponse
{
    public Guid Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public CouponType Type { get; set; }
    public decimal Amount { get; set; }
    public Guid CampaignId { get; set; }
    public int PerVisitorPurchaseLimit { get; set; }
    public List<string> Whitelist { get; set; } = new();
    public List<string> Blacklist { get; set; } = new();
    public DateTime ValidFromUtc { get; set; }
    public DateTime ValidToUtc { get; set; }
    public bool Active { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
    public int RedemptionCount { get; set; }
}

public class CreateCouponRequest
{
    [Required, MaxLength(64)]
    public string Code { get; set; } = string.Empty;

    [Required] public CouponType Type { get; set; }

    [Range(0, double.MaxValue)]
    public decimal Amount { get; set; }

    [Required] public Guid CampaignId { get; set; }

    [Range(0, int.MaxValue)]
    public int PerVisitorPurchaseLimit { get; set; } = 1;

    public List<string>? Whitelist { get; set; }
    public List<string>? Blacklist { get; set; }

    [Required] public DateTime ValidFromUtc { get; set; }
    [Required] public DateTime ValidToUtc { get; set; }

    public bool Active { get; set; } = true;
}

public class UpdateCouponRequest
{
    [Required] public CouponType Type { get; set; }

    [Range(0, double.MaxValue)]
    public decimal Amount { get; set; }

    [Range(0, int.MaxValue)]
    public int PerVisitorPurchaseLimit { get; set; } = 1;

    public List<string>? Whitelist { get; set; }
    public List<string>? Blacklist { get; set; }

    [Required] public DateTime ValidFromUtc { get; set; }
    [Required] public DateTime ValidToUtc { get; set; }

    public bool Active { get; set; } = true;
}
