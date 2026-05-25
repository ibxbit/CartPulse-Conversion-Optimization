namespace CartPulse.Shared.Dtos.Canary;

public class CanaryEvaluationResponse
{
    public Guid CanaryConfigId { get; set; }
    public string EntityType { get; set; } = string.Empty;
    public string EntityId { get; set; } = string.Empty;
    public int CanarySamples { get; set; }
    public int Successes { get; set; }
    public decimal SuccessRate { get; set; }
    public decimal Threshold { get; set; }
    public bool BelowThreshold { get; set; }
    public bool RollbackTriggered { get; set; }
    public string? RollbackReason { get; set; }
    public Guid? RolledBackToVersionId { get; set; }
    public Guid? NotificationId { get; set; }
}

public class CanaryRollbackResponse
{
    public Guid CanaryConfigId { get; set; }
    public bool Applied { get; set; }
    public string? Reason { get; set; }
    public Guid? RolledBackToVersionId { get; set; }
    public Guid? NewVersionId { get; set; }
    public Guid? NotificationId { get; set; }
}
