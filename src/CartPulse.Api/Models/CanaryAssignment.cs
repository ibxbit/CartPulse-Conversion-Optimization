namespace CartPulse.Api.Models;

public class CanaryAssignment
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string VisitorId { get; set; } = string.Empty;
    public Guid CanaryConfigId { get; set; }
    public CanaryConfig CanaryConfig { get; set; } = null!;
    public bool InCanary { get; set; }
    public string? VariantTag { get; set; }
    public DateTime AssignedAtUtc { get; set; } = DateTime.UtcNow;
}
