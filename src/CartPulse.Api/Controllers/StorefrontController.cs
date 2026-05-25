using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using CartPulse.Api.Authorization;
using CartPulse.Api.Services.Merchandising;
using CartPulse.Shared.Dtos.Merchandising;
using CartPulse.Shared.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CartPulse.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public sealed class StorefrontController : ControllerBase
{
    private readonly ITagSortService _service;

    public StorefrontController(ITagSortService service)
    {
        _service = service;
    }

    [HttpGet("preview/{channel}")]
    public async Task<ActionResult<StorefrontPreviewResponse>> Preview(
        string channel,
        [FromQuery] string? visitorId,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(channel))
        {
            return BadRequest(new { error = "channel_required" });
        }
        return Ok(await _service.ResolveStorefrontAsync(channel, visitorId, ct));
    }

    // ----- ProductTagSortRule CRUD -----

    [HttpGet("tag-sort-rules")]
    [RequireRole(UserRole.Admin)]
    public async Task<ActionResult<List<TagSortRuleResponse>>> ListRules(
        [FromQuery] string? channel,
        CancellationToken ct)
    {
        return Ok(await _service.ListRulesAsync(channel, ct));
    }

    [HttpPost("tag-sort-rules")]
    [RequireRole(UserRole.Admin)]
    public async Task<IActionResult> CreateRule([FromBody] CreateTagSortRuleRequest request, CancellationToken ct)
    {
        if (!ModelState.IsValid) return BadRequest(ModelState);
        var result = await _service.CreateRuleAsync(request, ResolveActorId(), ct);
        return ToHttp(result);
    }

    [HttpPut("tag-sort-rules/{id:guid}")]
    [RequireRole(UserRole.Admin)]
    public async Task<IActionResult> UpdateRule(Guid id, [FromBody] UpdateTagSortRuleRequest request, CancellationToken ct)
    {
        if (!ModelState.IsValid) return BadRequest(ModelState);
        var result = await _service.UpdateRuleAsync(id, request, ResolveActorId(), ct);
        return ToHttp(result);
    }

    [HttpDelete("tag-sort-rules/{id:guid}")]
    [RequireRole(UserRole.Admin)]
    public async Task<IActionResult> DeleteRule(Guid id, CancellationToken ct)
    {
        var result = await _service.DeleteRuleAsync(id, ResolveActorId(), ct);
        return result.Status == MerchStatus.Success ? NoContent() : ToHttp(result);
    }

    private Guid? ResolveActorId()
    {
        var claim = User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value
            ?? User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        return Guid.TryParse(claim, out var id) ? id : null;
    }

    private IActionResult ToHttp(MerchResult<TagSortRuleResponse> result) => result.Status switch
    {
        MerchStatus.Success => Ok(result.Payload),
        MerchStatus.NotFound => NotFound(new { error = result.ErrorCode, message = result.Message }),
        MerchStatus.Conflict => Conflict(new { error = result.ErrorCode, message = result.Message }),
        MerchStatus.Validation => BadRequest(new { error = result.ErrorCode, message = result.Message }),
        _ => StatusCode(StatusCodes.Status500InternalServerError)
    };
}
