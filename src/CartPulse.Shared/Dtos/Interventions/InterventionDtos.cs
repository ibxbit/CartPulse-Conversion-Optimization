using System.ComponentModel.DataAnnotations;
using CartPulse.Shared.Enums;

namespace CartPulse.Shared.Dtos.Interventions;

public class InterventionVariantInput
{
    [Required, MaxLength(8)]
    public string VariantTag { get; set; } = "A";

    [Range(0, 100)]
    public int WeightPercent { get; set; }

    [MaxLength(2048)]
    public string? Payload { get; set; }
}

public class InterventionVariantResponse
{
    public Guid Id { get; set; }
    public string VariantTag { get; set; } = string.Empty;
    public int WeightPercent { get; set; }
    public string? Payload { get; set; }
    public DateTime CreatedAtUtc { get; set; }
}

public class InterventionResponse
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public InterventionType Type { get; set; }
    public int Priority { get; set; }
    public int CooldownHours { get; set; }
    public decimal? DiscountPercent { get; set; }
    public decimal? FreeShippingThresholdUsd { get; set; }
    public int? CountdownMinutes { get; set; }
    public string? MessageTemplate { get; set; }
    public bool Active { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
    public List<InterventionVariantResponse> Variants { get; set; } = new();
}

public class CreateInterventionRequest
{
    [Required, MaxLength(128)]
    public string Name { get; set; } = string.Empty;

    [Required] public InterventionType Type { get; set; }

    [Range(1, 10)] public int Priority { get; set; } = 1;
    [Range(1, 24)] public int CooldownHours { get; set; } = 1;

    [Range(5, 25)]
    public decimal? DiscountPercent { get; set; }

    [Range(0, double.MaxValue)]
    public decimal? FreeShippingThresholdUsd { get; set; }

    public int? CountdownMinutes { get; set; }

    [MaxLength(2048)]
    public string? MessageTemplate { get; set; }

    public bool Active { get; set; } = true;

    public List<InterventionVariantInput> Variants { get; set; } = new();
}

public class UpdateInterventionRequest
{
    [Required, MaxLength(128)]
    public string Name { get; set; } = string.Empty;

    [Required] public InterventionType Type { get; set; }

    [Range(1, 10)] public int Priority { get; set; } = 1;
    [Range(1, 24)] public int CooldownHours { get; set; } = 1;

    [Range(5, 25)]
    public decimal? DiscountPercent { get; set; }

    [Range(0, double.MaxValue)]
    public decimal? FreeShippingThresholdUsd { get; set; }

    public int? CountdownMinutes { get; set; }

    [MaxLength(2048)]
    public string? MessageTemplate { get; set; }

    public bool Active { get; set; } = true;

    public List<InterventionVariantInput> Variants { get; set; } = new();
}
