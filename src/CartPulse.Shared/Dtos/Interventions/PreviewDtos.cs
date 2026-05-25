using System.ComponentModel.DataAnnotations;

namespace CartPulse.Shared.Dtos.Interventions;

public class InterventionPreviewRequest
{
    [Required, MaxLength(128)]
    public string VisitorId { get; set; } = string.Empty;

    public bool RecordTrigger { get; set; } = true;
}

public class InterventionPreviewResponse
{
    public Guid InterventionId { get; set; }
    public string Status { get; set; } = string.Empty; // "rendered" | "in_cooldown" | "no_variants" | "inactive" | "not_found"
    public Guid? VariantId { get; set; }
    public string? VariantTag { get; set; }
    public string? Payload { get; set; }
    public DateTime? CooldownUntilUtc { get; set; }
    public Guid? TriggerId { get; set; }
}
