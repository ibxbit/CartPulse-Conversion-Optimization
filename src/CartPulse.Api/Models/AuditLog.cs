using CartPulse.Shared.Enums;

namespace CartPulse.Api.Models;

public class AuditLog
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid? ActorUserId { get; set; }
    public string ActorUsername { get; set; } = string.Empty;
    public string Action { get; set; } = string.Empty;
    public string ResourceType { get; set; } = string.Empty;
    public string? ResourceId { get; set; }
    public AuditOutcome Outcome { get; set; } = AuditOutcome.Success;
    public DateTime AtUtc { get; set; } = DateTime.UtcNow;
    public string? Details { get; set; }
}
