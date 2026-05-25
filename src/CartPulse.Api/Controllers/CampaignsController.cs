using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using CartPulse.Api.Authorization;
using CartPulse.Api.Services.Merchandising;
using CartPulse.Shared.Dtos.Merchandising;
using CartPulse.Shared.Enums;
using Microsoft.AspNetCore.Mvc;

namespace CartPulse.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[RequireRole(UserRole.Admin)]
public sealed class CampaignsController : ControllerBase
{
    private readonly ICampaignService _service;

    public CampaignsController(ICampaignService service)
    {
        _service = service;
    }

    [HttpGet]
    public async Task<ActionResult<List<CampaignResponse>>> List([FromQuery] bool? activeOnly, CancellationToken ct)
    {
        return Ok(await _service.ListAsync(activeOnly, ct));
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<CampaignResponse>> Get(Guid id, CancellationToken ct)
    {
        var item = await _service.GetAsync(id, ct);
        if (item is null) return NotFound(new { error = "campaign_not_found" });
        return Ok(item);
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateCampaignRequest request, CancellationToken ct)
    {
        if (!ModelState.IsValid) return BadRequest(ModelState);
        var result = await _service.CreateAsync(request, ResolveActorId(), ct);
        return ToHttp(result, c => CreatedAtAction(nameof(Get), new { id = c.Id }, c));
    }

    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateCampaignRequest request, CancellationToken ct)
    {
        if (!ModelState.IsValid) return BadRequest(ModelState);
        var result = await _service.UpdateAsync(id, request, ResolveActorId(), ct);
        return ToHttp(result);
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        var result = await _service.DeleteAsync(id, ResolveActorId(), ct);
        return ToHttp(result, _ => NoContent(), onSuccessNoBody: NoContent());
    }

    private Guid? ResolveActorId()
    {
        var claim = User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value
            ?? User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        return Guid.TryParse(claim, out var id) ? id : null;
    }

    private IActionResult ToHttp(
        MerchResult<CampaignResponse> result,
        Func<CampaignResponse, IActionResult>? onSuccess = null,
        IActionResult? onSuccessNoBody = null)
    {
        return result.Status switch
        {
            MerchStatus.Success => result.Payload is not null
                ? (onSuccess is not null ? onSuccess(result.Payload) : Ok(result.Payload))
                : (onSuccessNoBody ?? Ok()),
            MerchStatus.NotFound => NotFound(new { error = result.ErrorCode, message = result.Message }),
            MerchStatus.Conflict => Conflict(new { error = result.ErrorCode, message = result.Message }),
            MerchStatus.Validation => BadRequest(new { error = result.ErrorCode, message = result.Message }),
            _ => StatusCode(StatusCodes.Status500InternalServerError)
        };
    }
}
