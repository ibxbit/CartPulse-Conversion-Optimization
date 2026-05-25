namespace CartPulse.Shared.Dtos.Versions;

public class VersionDiffResponse
{
    public Guid CurrentVersionId { get; set; }
    public Guid? PreviousVersionId { get; set; }
    public string EntityType { get; set; } = string.Empty;
    public string EntityId { get; set; } = string.Empty;
    public List<VersionDiffEntry> Entries { get; set; } = new();
}
