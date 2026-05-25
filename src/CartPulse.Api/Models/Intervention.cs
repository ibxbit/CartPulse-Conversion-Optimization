using CartPulse.Shared.Enums;

namespace CartPulse.Api.Models;

public class Intervention
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = string.Empty;
    public InterventionType Type { get; set; }
    public int Priority { get; set; } = 1;
    public int CooldownHours { get; set; } = 1;
    public decimal? DiscountPercent { get; set; }
    public decimal? FreeShippingThresholdUsd { get; set; }
    public int? CountdownMinutes { get; set; }
    public string? MessageTemplate { get; set; }
    public bool Active { get; set; } = true;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

    public ICollection<InterventionVariant> Variants { get; set; } = new List<InterventionVariant>();
    public ICollection<InterventionTrigger> Triggers { get; set; } = new List<InterventionTrigger>();
}
