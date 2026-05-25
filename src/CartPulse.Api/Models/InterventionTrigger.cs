namespace CartPulse.Api.Models;

public class InterventionTrigger
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid InterventionId { get; set; }
    public Intervention Intervention { get; set; } = null!;
    public Guid? VariantId { get; set; }
    public string VisitorId { get; set; } = string.Empty;
    public DateTime TriggeredAtUtc { get; set; } = DateTime.UtcNow;
    public bool ConvertedToSuccess { get; set; }
}
