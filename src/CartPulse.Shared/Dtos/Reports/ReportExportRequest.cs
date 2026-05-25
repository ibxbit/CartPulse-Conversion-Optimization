using System.ComponentModel.DataAnnotations;
using CartPulse.Shared.Enums;

namespace CartPulse.Shared.Dtos.Reports;

public class ReportExportRequest
{
    [Required] public DateTime From { get; set; }
    [Required] public DateTime To { get; set; }

    [MaxLength(128)]
    public string? ProductCategory { get; set; }

    public AbandonmentCategory? AbandonmentType { get; set; }
}
