using CartPulse.Api.Services.Recommendations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CartPulse.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public sealed class RecommendationsController : ControllerBase
{
    private readonly IRecommendationService _service;

    public RecommendationsController(IRecommendationService service)
    {
        _service = service;
    }

    [HttpGet]
    public async Task<ActionResult<RecommendationResult>> Get(
        [FromQuery] string? visitorId,
        [FromQuery] string? category,
        [FromQuery] int? limit,
        CancellationToken ct)
    {
        var result = await _service.GetAsync(visitorId, category, limit, ct);
        return Ok(result);
    }
}
