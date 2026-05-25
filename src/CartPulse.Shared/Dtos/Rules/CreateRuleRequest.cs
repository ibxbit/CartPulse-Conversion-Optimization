using System.ComponentModel.DataAnnotations;
using CartPulse.Shared.Enums;

namespace CartPulse.Shared.Dtos.Rules;

public class CreateRuleRequest
{
    [Required, MaxLength(128)]
    public string Name { get; set; } = string.Empty;

    [Required]
    public AbandonmentCategory Category { get; set; }

    [Range(0, double.MaxValue)]
    public decimal? CartValueThreshold { get; set; }

    [Range(0, int.MaxValue)]
    public int? IdleSecondsThreshold { get; set; }

    [MaxLength(256)]
    public string? PageScope { get; set; }

    [Required, RegularExpression("AND|OR", ErrorMessage = "Operator must be AND or OR.")]
    public string Operator { get; set; } = "AND";

    public bool Active { get; set; } = true;
}
