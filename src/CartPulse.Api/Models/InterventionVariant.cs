namespace CartPulse.Api.Models;

public class InterventionVariant
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid InterventionId { get; set; }
    public Intervention Intervention { get; set; } = null!;
    public string VariantTag { get; set; } = "A";
    public int WeightPercent { get; set; } = 50;
    public string? Payload { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}
