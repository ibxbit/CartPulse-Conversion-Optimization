namespace CartPulse.Shared.Dtos.Versions;

public class RevertResponse
{
    public bool Applied { get; set; }
    public string? Reason { get; set; }
    public Guid? NewVersionId { get; set; }
    public Guid SourceVersionId { get; set; }
    public string EntityType { get; set; } = string.Empty;
    public string EntityId { get; set; } = string.Empty;
}
