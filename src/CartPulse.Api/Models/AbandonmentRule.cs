using CartPulse.Shared.Enums;

namespace CartPulse.Api.Models;

public class AbandonmentRule
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = string.Empty;
    public AbandonmentCategory Category { get; set; }
    public decimal? CartValueThreshold { get; set; }
    public int? IdleSecondsThreshold { get; set; }
    public string? PageScope { get; set; }
    public string Operator { get; set; } = "AND";
    public bool Active { get; set; } = true;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}
