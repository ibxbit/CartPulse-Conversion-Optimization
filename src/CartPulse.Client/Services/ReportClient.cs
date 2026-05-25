using CartPulse.Shared.Dtos.Reports;

namespace CartPulse.Client.Services;

public sealed class ReportClient
{
    public const int ChartCap = 20;
    public const int MaxRangeDays = 90;
    public const int FixedBaseCharts = 6;
    public const int PerProductChartCap = 10;

    private readonly ApiClient _api;

    public ReportClient(ApiClient api)
    {
        _api = api;
    }

    public Task<ApiResult<ReportExportResponse>> ExportAsync(ReportExportRequest request, CancellationToken ct = default)
        => _api.SendJsonAsync<ReportExportRequest, ReportExportResponse>(
            HttpMethod.Post,
            "api/reports/export",
            request,
            ct);

    public string BuildDownloadUrl(Guid reportId) => $"api/reports/download/{reportId}";

    // Fetches the PDF bytes with the SPA's auth header attached. The Reports
    // page passes these to a JS Blob/save helper; we cannot use a bare
    // <a href> because the browser does not forward the Bearer JWT on plain
    // navigations and the [Authorize] endpoint would 401.
    public Task<ApiResult<byte[]>> DownloadPdfAsync(Guid reportId, CancellationToken ct = default)
        => _api.GetBytesAsync(BuildDownloadUrl(reportId), ct);

    public static (int Min, int Max) EstimateChartCount(ReportExportRequest request)
    {
        var abandonmentBuckets = request.AbandonmentType.HasValue ? 1 : 5;
        // Per-product charts depend on how many products fall in scope; we cannot know
        // without querying. Show a conservative range from 0 to PerProductChartCap.
        var min = FixedBaseCharts + abandonmentBuckets;
        var max = FixedBaseCharts + abandonmentBuckets + PerProductChartCap;
        return (min, max);
    }
}
