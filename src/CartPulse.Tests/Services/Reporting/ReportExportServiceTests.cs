using CartPulse.Api.Models;
using CartPulse.Api.Security;
using CartPulse.Api.Services.Reporting;
using CartPulse.Api.Util;
using CartPulse.Shared.Dtos.Reports;
using CartPulse.Shared.Enums;
using CartPulse.Tests.TestHelpers;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace CartPulse.Tests.Services.Reporting;

/// <summary>
/// Unit tests for <see cref="ReportExportService"/>. Authorization paths
/// are exercised via planted <see cref="ReportExport"/> rows so the tests
/// stay isolated from the chart-rendering / PDF pipeline.
/// </summary>
public class ReportExportServiceTests
{
    private static readonly CurrentUser Owner =
        new(Guid.Parse("00000000-0000-0000-0000-0000000000a1"), "owner", UserRole.Analyst);

    private static readonly CurrentUser OtherAnalyst =
        new(Guid.Parse("00000000-0000-0000-0000-0000000000c3"), "other", UserRole.Analyst);

    private static readonly CurrentUser AdminUser =
        new(Guid.Parse("00000000-0000-0000-0000-0000000000a9"), "rootadmin", UserRole.Admin);

    private static ReportExportService NewService(CartPulse.Api.Data.AppDbContext ctx)
    {
        var renderer = new ChartRenderer(ctx);
        var pdf = new PdfDocumentBuilder(new TimeFormatter(TestConfig.Build()));
        return new ReportExportService(renderer, pdf, TestConfig.Build(), ctx, NullLogger<ReportExportService>.Instance);
    }

    [Fact]
    public async Task Export_RejectsWindowOver90Days()
    {
        using var f = new DbFactory();
        await using var ctx = f.CreateContext();
        var svc = NewService(ctx);

        var outcome = await svc.ExportAsync(new ReportExportRequest
        {
            From = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            To = new DateTime(2024, 5, 1, 0, 0, 0, DateTimeKind.Utc),
        }, Owner, default);
        Assert.Equal(ReportExportStatus.Validation, outcome.Status);
        Assert.Equal("window_too_large", outcome.ErrorCode);
    }

    [Fact]
    public async Task Export_RejectsInvertedWindow()
    {
        using var f = new DbFactory();
        await using var ctx = f.CreateContext();
        var svc = NewService(ctx);

        var outcome = await svc.ExportAsync(new ReportExportRequest
        {
            From = new DateTime(2024, 5, 1, 0, 0, 0, DateTimeKind.Utc),
            To = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc),
        }, Owner, default);
        Assert.Equal(ReportExportStatus.Validation, outcome.Status);
        Assert.Equal("invalid_window", outcome.ErrorCode);
    }

    [Fact]
    public async Task ResolveDownload_OwnerIsAuthorized_WhenMetadataAndFileExist()
    {
        using var f = new DbFactory();
        await using var ctx = f.CreateContext();
        var svc = NewService(ctx);

        var (id, path) = await PlantReportAsync(ctx, Owner);
        try
        {
            var download = await svc.ResolveDownloadAsync(id, Owner, default);
            Assert.Equal(ReportDownloadStatus.Authorized, download.Status);
            Assert.Equal(path, download.FilePath);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public async Task ResolveDownload_AdminIsAuthorized_EvenIfNotOwner()
    {
        using var f = new DbFactory();
        await using var ctx = f.CreateContext();
        var svc = NewService(ctx);

        var (id, path) = await PlantReportAsync(ctx, Owner);
        try
        {
            var download = await svc.ResolveDownloadAsync(id, AdminUser, default);
            Assert.Equal(ReportDownloadStatus.Authorized, download.Status);
            Assert.Equal(path, download.FilePath);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public async Task ResolveDownload_NonOwnerNonAdmin_IsForbidden()
    {
        using var f = new DbFactory();
        await using var ctx = f.CreateContext();
        var svc = NewService(ctx);

        var (id, path) = await PlantReportAsync(ctx, Owner);
        try
        {
            var download = await svc.ResolveDownloadAsync(id, OtherAnalyst, default);
            Assert.Equal(ReportDownloadStatus.Forbidden, download.Status);
            Assert.Null(download.FilePath);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public async Task ResolveDownload_UnknownId_IsNotFound_NoEnumerationLeak()
    {
        using var f = new DbFactory();
        await using var ctx = f.CreateContext();
        var svc = NewService(ctx);

        var random = Guid.NewGuid();
        var download = await svc.ResolveDownloadAsync(random, OtherAnalyst, default);
        // Bare 'NotFound' even though the requester is not authorized — by design,
        // we never let a non-owner distinguish "doesn't exist" from "exists but blocked".
        Assert.Equal(ReportDownloadStatus.NotFound, download.Status);
    }

    [Fact]
    public async Task ResolveDownload_FileMissingOnDisk_ReturnsNotFound_EvenForOwner()
    {
        using var f = new DbFactory();
        await using var ctx = f.CreateContext();
        var svc = NewService(ctx);

        // Plant metadata that points at a path we then delete.
        var (id, path) = await PlantReportAsync(ctx, Owner);
        if (File.Exists(path)) File.Delete(path);

        var download = await svc.ResolveDownloadAsync(id, Owner, default);
        Assert.Equal(ReportDownloadStatus.NotFound, download.Status);
    }

    [Fact]
    public async Task ResolveDownload_FileTruncatedToZeroBytes_ReturnsNotFound()
    {
        using var f = new DbFactory();
        await using var ctx = f.CreateContext();
        var svc = NewService(ctx);

        // Plant metadata + a zero-byte file, simulating a half-written
        // export or a quota-truncated artifact. The service must surface
        // this as 404 rather than emitting a download URL that streams
        // an empty PDF.
        var (id, path) = await PlantReportAsync(ctx, Owner);
        try
        {
            File.WriteAllBytes(path, Array.Empty<byte>());
            var download = await svc.ResolveDownloadAsync(id, Owner, default);
            Assert.Equal(ReportDownloadStatus.NotFound, download.Status);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void BuildDownloadUrl_IsRelativeAndContainsReportId()
    {
        var id = Guid.Parse("11112222-3333-4444-5555-666677778888");
        var url = ReportExportService.BuildDownloadUrl(id);

        // Stable, environment-safe contract:
        //   - relative URL only (no scheme / host / port baked in)
        //   - matches `/api/reports/download/{id}` (the controller route)
        //   - id formatted as the canonical 8-4-4-4-12 GUID string
        Assert.StartsWith("/api/reports/download/", url);
        Assert.EndsWith(id.ToString("D"), url);
        Assert.False(url.Contains("://"),
            "Download URL must be relative — no scheme/host should leak into responses.");
    }

    /// <summary>
    /// Inserts a ReportExport row + writes a small file at the resolved path,
    /// bypassing the chart renderer (which uses SQL features SQLite doesn't translate).
    /// </summary>
    private static async Task<(Guid Id, string Path)> PlantReportAsync(
        CartPulse.Api.Data.AppDbContext ctx,
        CurrentUser owner)
    {
        var id = Guid.NewGuid();
        var outputDir = Path.Combine(Path.GetTempPath(), "cartpulse-test-reports");
        Directory.CreateDirectory(outputDir);
        var path = Path.Combine(outputDir, $"report_{id:N}.pdf");
        await File.WriteAllBytesAsync(path, new byte[] { 0x25, 0x50, 0x44, 0x46 }); // "%PDF"

        ctx.ReportExports.Add(new ReportExport
        {
            Id = id,
            OwnerUserId = owner.UserId,
            OwnerUsername = owner.Username,
            FileName = Path.GetFileName(path),
            FilePath = path,
            FileSizeBytes = 4,
            GeneratedAtUtc = DateTime.UtcNow,
            FromUtc = DateTime.UtcNow.AddDays(-7),
            ToUtc = DateTime.UtcNow,
            ChartCount = 0,
            ChartsAvailable = 0,
            ChartCap = 20,
            ChartsTruncated = false
        });
        await ctx.SaveChangesAsync();
        return (id, path);
    }
}
