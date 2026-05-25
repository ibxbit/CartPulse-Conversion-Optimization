using System.Globalization;
using CartPulse.Api.Services.Dashboard;
using CartPulse.Shared.Dtos.Dashboard;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CartPulse.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public sealed class DashboardController : ControllerBase
{
    private readonly IDashboardQueryService _query;

    public DashboardController(IDashboardQueryService query)
    {
        _query = query;
    }

    [HttpGet("top-abandoned")]
    public async Task<ActionResult<List<TopAbandonedItem>>> TopAbandoned(
        [FromQuery] int? limit,
        CancellationToken ct)
    {
        return Ok(await _query.GetTopAbandonedAsync(limit, ct));
    }

    [HttpGet("heatmap")]
    public async Task<ActionResult<HeatmapResponse>> Heatmap(
        [FromQuery] string? date,
        CancellationToken ct)
    {
        DateTime localDate;
        if (string.IsNullOrWhiteSpace(date))
        {
            localDate = DateTime.UtcNow.Date;
        }
        else if (!DateTime.TryParseExact(
            date,
            "yyyy-MM-dd",
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out localDate))
        {
            return BadRequest(new { error = "invalid_date", message = "date must be YYYY-MM-DD." });
        }

        return Ok(await _query.GetHeatmapAsync(localDate, ct));
    }

    [HttpGet("funnel")]
    public async Task<ActionResult<FunnelResponse>> Funnel(
        [FromQuery] DateTime? from,
        [FromQuery] DateTime? to,
        CancellationToken ct)
    {
        return Ok(await _query.GetFunnelAsync(from, to, ct));
    }

    // Surfaces the same metric the alert scanner uses ("recent abandonment
    // rate") so a user who sees a notification reading "Cart abandonment
    // spike: 80% in last hour" can verify it against a live dashboard value.
    [HttpGet("recent-abandonment")]
    public async Task<ActionResult<RecentAbandonmentResponse>> RecentAbandonment(
        [FromQuery] int? windowMinutes,
        CancellationToken ct)
    {
        return Ok(await _query.GetRecentAbandonmentAsync(windowMinutes, ct));
    }
}
