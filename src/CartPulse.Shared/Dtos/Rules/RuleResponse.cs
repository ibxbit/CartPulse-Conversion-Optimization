using CartPulse.Shared.Enums;

namespace CartPulse.Shared.Dtos.Rules;

public class RuleResponse
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public AbandonmentCategory Category { get; set; }
    public decimal? CartValueThreshold { get; set; }
    public int? IdleSecondsThreshold { get; set; }
    public string? PageScope { get; set; }
    public string Operator { get; set; } = "AND";
    public bool Active { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
}
