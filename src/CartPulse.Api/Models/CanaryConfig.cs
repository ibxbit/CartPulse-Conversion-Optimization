namespace CartPulse.Api.Models;

public class CanaryConfig
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string EntityType { get; set; } = string.Empty;
    public string EntityId { get; set; } = string.Empty;
    public int Percentage { get; set; }
    public decimal SuccessThreshold { get; set; }
    public bool IsActive { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

    public ICollection<CanaryAssignment> Assignments { get; set; } = new List<CanaryAssignment>();
}
