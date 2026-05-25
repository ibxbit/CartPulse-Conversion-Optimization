namespace CartPulse.Shared.Dtos.Versions;

public class VersionSummary
{
    public Guid Id { get; set; }
    public string EntityType { get; set; } = string.Empty;
    public string EntityId { get; set; } = string.Empty;
    public Guid? ChangedByUserId { get; set; }
    public DateTime ChangedAtUtc { get; set; }
    public string ChangedAtServerLocal { get; set; } = string.Empty;
    public string? Note { get; set; }
}
