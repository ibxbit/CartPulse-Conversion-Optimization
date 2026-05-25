namespace CartPulse.Api.Models;

/// <summary>
/// Persisted metadata for a generated report. Used to enforce object-level
/// authorization on /api/reports/download/{id}: the requesting principal must
/// be the owner that generated the report, or an Admin.
/// </summary>
public class ReportExport
{
    public Guid Id { get; set; }
    public Guid OwnerUserId { get; set; }
    public string OwnerUsername { get; set; } = string.Empty;

    public string FileName { get; set; } = string.Empty;
    public string FilePath { get; set; } = string.Empty;
    public long FileSizeBytes { get; set; }

    public DateTime GeneratedAtUtc { get; set; }
    public DateTime FromUtc { get; set; }
    public DateTime ToUtc { get; set; }
    public int ChartCount { get; set; }
    public int ChartsAvailable { get; set; }
    public int ChartCap { get; set; }
    public bool ChartsTruncated { get; set; }
}
