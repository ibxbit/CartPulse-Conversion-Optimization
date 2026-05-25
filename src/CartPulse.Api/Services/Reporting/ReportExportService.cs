using CartPulse.Api.Data;
using CartPulse.Api.Models;
using CartPulse.Api.Security;
using CartPulse.Shared.Dtos.Reports;
using CartPulse.Shared.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace CartPulse.Api.Services.Reporting;

public enum ReportExportStatus
{
    Success = 0,
    Validation = 1,
    Failure = 2
}

public sealed record ReportExportOutcome(
    ReportExportStatus Status,
    string? ErrorCode = null,
    string? Message = null,
    ReportExportResponse? Payload = null);

/// <summary>
/// Result of resolving a report download.
/// <list type="bullet">
///   <item><see cref="NotFound"/> — no report row exists (or its file is missing on disk).</item>
///   <item><see cref="Forbidden"/> — the row exists, but the requester is neither the owner nor an Admin.</item>
///   <item><see cref="Authorized"/> — caller is allowed; <see cref="FilePath"/> / <see cref="FileName"/> are populated.</item>
/// </list>
/// </summary>
public enum ReportDownloadStatus
{
    Authorized = 0,
    NotFound = 1,
    Forbidden = 2
}

public sealed record ReportDownloadResult(
    ReportDownloadStatus Status,
    string? FilePath = null,
    string? FileName = null,
    Guid? OwnerUserId = null);

public interface IReportExportService
{
    public const int MaxChartsPerExport = 20;
    public const int MaxFilterRangeDays = 90;

    /// <summary>
    /// Generates a report and persists ownership metadata so subsequent downloads
    /// can be authorized. The owner is the authenticated principal that initiated
    /// the export.
    /// </summary>
    Task<ReportExportOutcome> ExportAsync(
        ReportExportRequest request,
        CurrentUser owner,
        CancellationToken ct);

    /// <summary>Computes the on-disk path for a report id (does not check existence).</summary>
    string ResolveFilePath(Guid reportId);

    /// <summary>
    /// Resolves a download request with object-level authorization.
    /// Returns <see cref="ReportDownloadStatus.NotFound"/> if no metadata row exists
    /// — this prevents leaking the existence of reports owned by others.
    /// Returns <see cref="ReportDownloadStatus.Forbidden"/> only when a metadata row
    /// exists and the requester is neither the owner nor an Admin.
    /// </summary>
    Task<ReportDownloadResult> ResolveDownloadAsync(
        Guid reportId,
        CurrentUser requester,
        CancellationToken ct);
}

public sealed class ReportExportService : IReportExportService
{
    /// <summary>
    /// Stable relative download URL prefix. Kept as a single constant so
    /// the URL emitted by the export response always matches the route
    /// the <c>ReportsController.Download</c> action lives at, regardless
    /// of how the API is hosted (port, scheme, reverse proxy prefix).
    /// </summary>
    internal const string DownloadUrlPrefix = "/api/reports/download/";

    private readonly IChartRenderer _chartRenderer;
    private readonly IPdfDocumentBuilder _pdfBuilder;
    private readonly IConfiguration _configuration;
    private readonly AppDbContext _db;
    private readonly ILogger<ReportExportService> _logger;

    public ReportExportService(
        IChartRenderer chartRenderer,
        IPdfDocumentBuilder pdfBuilder,
        IConfiguration configuration,
        AppDbContext db,
        ILogger<ReportExportService> logger)
    {
        _chartRenderer = chartRenderer;
        _pdfBuilder = pdfBuilder;
        _configuration = configuration;
        _db = db;
        _logger = logger;
    }

    /// <summary>
    /// Builds the deterministic, environment-safe download URL for a given
    /// report id. The URL is always relative (`/api/reports/download/...`)
    /// so it is correct behind a reverse proxy, with or without HTTPS, and
    /// across host renames. Clients prepend their own origin.
    /// </summary>
    internal static string BuildDownloadUrl(Guid reportId)
        => DownloadUrlPrefix + reportId.ToString("D");

    public async Task<ReportExportOutcome> ExportAsync(
        ReportExportRequest request,
        CurrentUser owner,
        CancellationToken ct)
    {
        var fromUtc = ToUtc(request.From);
        var toUtc = ToUtc(request.To);

        if (toUtc <= fromUtc)
        {
            return new ReportExportOutcome(
                ReportExportStatus.Validation,
                "invalid_window",
                "To must be greater than From.");
        }

        var span = toUtc - fromUtc;
        var maxDays = _configuration.GetValue<int?>("Reports:MaxFilterRangeDays")
            ?? IReportExportService.MaxFilterRangeDays;
        if (span > TimeSpan.FromDays(maxDays))
        {
            return new ReportExportOutcome(
                ReportExportStatus.Validation,
                "window_too_large",
                $"Date range {span.TotalDays:F0} days exceeds maximum allowed {maxDays} days.");
        }

        var generated = await _chartRenderer.GenerateAsync(request, fromUtc, toUtc, ct);
        var maxCharts = _configuration.GetValue<int?>("Reports:MaxChartsPerExport")
            ?? IReportExportService.MaxChartsPerExport;
        var truncated = generated.Count > maxCharts;
        var charts = truncated ? generated.Take(maxCharts).ToList() : generated;

        string? warning = null;
        if (truncated)
        {
            warning = $"Filter set produced {generated.Count} charts; rendered the first {maxCharts} in deterministic order.";
        }

        var reportId = Guid.NewGuid();
        var nowUtc = DateTime.UtcNow;
        var context = new PdfBuildContext
        {
            ReportId = reportId,
            Filter = request,
            FromUtc = fromUtc,
            ToUtc = toUtc,
            GeneratedAtUtc = nowUtc,
            ChartsAvailable = generated.Count,
            Warning = warning
        };

        byte[] pdfBytes;
        try
        {
            pdfBytes = _pdfBuilder.Build(context, charts);
        }
        catch (Exception ex)
        {
            return new ReportExportOutcome(
                ReportExportStatus.Failure,
                "pdf_build_failed",
                ex.Message);
        }

        var path = ResolveFilePath(reportId);
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        try
        {
            await File.WriteAllBytesAsync(path, pdfBytes, ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex,
                "Report {ReportId}: failed to persist PDF at {Path}",
                reportId, path);
            return new ReportExportOutcome(
                ReportExportStatus.Failure,
                "file_write_failed",
                ex.Message);
        }

        // Post-write verification — protects against silently broken
        // downloads. If the file is missing, zero bytes, or smaller than
        // what we just wrote (e.g. quota truncation, a filesystem that
        // dropped the write), reject the export with a clear error code
        // instead of returning a URL that will produce a 404 / corrupt
        // download. We also avoid persisting the ReportExports metadata
        // row in that case so no orphan record is left behind.
        var fileInfo = new FileInfo(path);
        if (!fileInfo.Exists || fileInfo.Length == 0 || fileInfo.Length < pdfBytes.LongLength)
        {
            _logger.LogError(
                "Report {ReportId}: post-write check failed (exists={Exists}, sizeOnDisk={SizeOnDisk}, expected={Expected}, path={Path})",
                reportId, fileInfo.Exists, fileInfo.Exists ? fileInfo.Length : 0L, pdfBytes.LongLength, path);

            // Best-effort cleanup of a half-written file so the next
            // export attempt starts from a clean slate.
            try { if (fileInfo.Exists) File.Delete(path); } catch { /* swallow */ }

            return new ReportExportOutcome(
                ReportExportStatus.Failure,
                "file_write_unverified",
                "Report PDF was written but failed the post-write integrity check. " +
                "No download URL was issued.");
        }
        var fileName = Path.GetFileName(path);

        // Persist ownership metadata BEFORE returning so that any subsequent
        // download is authorized against this row.
        _db.ReportExports.Add(new ReportExport
        {
            Id = reportId,
            OwnerUserId = owner.UserId,
            OwnerUsername = owner.Username,
            FileName = fileName,
            FilePath = path,
            FileSizeBytes = fileInfo.Length,
            GeneratedAtUtc = nowUtc,
            FromUtc = fromUtc,
            ToUtc = toUtc,
            ChartCount = charts.Count,
            ChartsAvailable = generated.Count,
            ChartCap = maxCharts,
            ChartsTruncated = truncated
        });
        await _db.SaveChangesAsync(ct);

        var response = new ReportExportResponse
        {
            ReportId = reportId,
            FileName = fileName,
            FilePath = path,
            DownloadUrl = BuildDownloadUrl(reportId),
            GeneratedAtUtc = nowUtc,
            ChartCount = charts.Count,
            ChartsAvailable = generated.Count,
            ChartCap = maxCharts,
            ChartsTruncated = truncated,
            Warning = warning,
            FileSizeBytes = fileInfo.Length,
            FromUtc = fromUtc,
            ToUtc = toUtc,
            ProductCategory = request.ProductCategory,
            AbandonmentType = request.AbandonmentType?.ToString(),
            OwnerUserId = owner.UserId
        };
        return new ReportExportOutcome(ReportExportStatus.Success, Payload: response);
    }

    public string ResolveFilePath(Guid reportId)
    {
        var dir = _configuration["Reports:PdfOutputPath"];
        if (string.IsNullOrWhiteSpace(dir)) dir = "./reports";
        return Path.Combine(Path.GetFullPath(dir), $"report_{reportId:N}.pdf");
    }

    public async Task<ReportDownloadResult> ResolveDownloadAsync(
        Guid reportId,
        CurrentUser requester,
        CancellationToken ct)
    {
        var meta = await _db.ReportExports
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.Id == reportId, ct);

        // No metadata row → treat as not-found regardless of disk state.
        // Removing the prior "file exists only" path closes the cross-user
        // enumeration vector (other users' reports cannot be probed by id).
        if (meta is null)
        {
            _logger.LogInformation(
                "Report download {ReportId} by user {UserId}: no metadata row → 404",
                reportId, requester.UserId);
            return new ReportDownloadResult(ReportDownloadStatus.NotFound);
        }

        var isOwner = meta.OwnerUserId == requester.UserId;
        var isAdmin = requester.Role == UserRole.Admin;
        if (!isOwner && !isAdmin)
        {
            _logger.LogWarning(
                "Report download {ReportId} by user {UserId}: forbidden (owner={OwnerUserId})",
                reportId, requester.UserId, meta.OwnerUserId);
            return new ReportDownloadResult(
                ReportDownloadStatus.Forbidden,
                OwnerUserId: meta.OwnerUserId);
        }

        // Authorized — but the file may have been pruned, the volume
        // remounted somewhere else, or the file truncated to zero. We
        // still want a clean 404 in those cases (the row was found, so
        // we are not leaking anything new by acknowledging the file is
        // gone), but we ALSO log this as a warning so ops can detect
        // metadata-vs-disk drift in production.
        FileInfo? fi = null;
        try
        {
            fi = new FileInfo(meta.FilePath);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex,
                "Report download {ReportId}: FileInfo lookup at {Path} threw — treating as 404",
                reportId, meta.FilePath);
        }

        if (fi is null || !fi.Exists || fi.Length == 0)
        {
            _logger.LogWarning(
                "Report download {ReportId}: metadata row present but file is missing/empty (path={Path}, exists={Exists}, size={Size}) — returning 404",
                reportId, meta.FilePath, fi?.Exists ?? false, fi?.Exists == true ? fi.Length : 0L);
            return new ReportDownloadResult(ReportDownloadStatus.NotFound);
        }

        return new ReportDownloadResult(
            ReportDownloadStatus.Authorized,
            FilePath: meta.FilePath,
            FileName: meta.FileName,
            OwnerUserId: meta.OwnerUserId);
    }

    private static DateTime ToUtc(DateTime input) => input.Kind switch
    {
        DateTimeKind.Utc => input,
        DateTimeKind.Local => input.ToUniversalTime(),
        _ => DateTime.SpecifyKind(input, DateTimeKind.Utc)
    };
}
