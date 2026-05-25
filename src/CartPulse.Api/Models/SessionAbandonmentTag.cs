using CartPulse.Shared.Enums;

namespace CartPulse.Api.Models;

public class SessionAbandonmentTag
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid SessionId { get; set; }
    public Session Session { get; set; } = null!;
    public Guid RuleId { get; set; }
    public AbandonmentRule Rule { get; set; } = null!;
    public AbandonmentCategory Category { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}
