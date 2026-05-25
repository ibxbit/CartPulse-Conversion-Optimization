using System.ComponentModel.DataAnnotations;

namespace CartPulse.Shared.Dtos.Canary;

public class CanaryConfigResponse
{
    public Guid Id { get; set; }
    public string EntityType { get; set; } = string.Empty;
    public string EntityId { get; set; } = string.Empty;
    public int Percentage { get; set; }
    public decimal SuccessThreshold { get; set; }
    public bool IsActive { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
}

public class CreateCanaryConfigRequest
{
    [Required, MaxLength(64)]
    public string EntityType { get; set; } = string.Empty;

    [Required, MaxLength(64)]
    public string EntityId { get; set; } = string.Empty;

    [Range(0, 100)]
    public int Percentage { get; set; } = 0;

    [Range(0, 1)]
    public decimal SuccessThreshold { get; set; } = 0.5m;

    public bool IsActive { get; set; } = false;
}

public class UpdateCanaryConfigRequest
{
    [Range(0, 100)]
    public int Percentage { get; set; }

    [Range(0, 1)]
    public decimal SuccessThreshold { get; set; }

    public bool IsActive { get; set; }
}

public class SetPercentageRequest
{
    [Range(0, 100)]
    public int Percentage { get; set; }
}
