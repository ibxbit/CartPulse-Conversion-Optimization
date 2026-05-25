namespace CartPulse.Shared.Dtos.Reports;

public class ReportExportResponse
{
    public Guid ReportId { get; set; }
    public string FileName { get; set; } = string.Empty;
    public string FilePath { get; set; } = string.Empty;
    public string DownloadUrl { get; set; } = string.Empty;

    /// <summary>UTC timestamp the report was generated. Storage format is UTC ISO-8601.</summary>
    public DateTime GeneratedAtUtc { get; set; }

    public int ChartCount { get; set; }
    public int ChartsAvailable { get; set; }
    public int ChartCap { get; set; }
    public bool ChartsTruncated { get; set; }
    public string? Warning { get; set; }
    public long FileSizeBytes { get; set; }
    public DateTime FromUtc { get; set; }
    public DateTime ToUtc { get; set; }
    public string? ProductCategory { get; set; }
    public string? AbandonmentType { get; set; }

    /// <summary>
    /// Authenticated user that owns the generated report. Only this user
    /// (or an Admin) is permitted to download via the DownloadUrl.
    /// </summary>
    public Guid OwnerUserId { get; set; }
}
