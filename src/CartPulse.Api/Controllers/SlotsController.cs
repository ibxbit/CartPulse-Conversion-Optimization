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
public sealed class SlotsController : ControllerBase
{
    private readonly ISlotService _service;

    public SlotsController(ISlotService service)
    {
        _service = service;
    }

    // ----- MerchandisingSlot -----

    [HttpGet]
    public async Task<ActionResult<List<SlotResponse>>> ListSlots(
        [FromQuery] Guid? campaignId,
        [FromQuery] string? channel,
        CancellationToken ct)
    {
        return Ok(await _service.ListSlotsAsync(campaignId, channel, ct));
    }

    [HttpPost]
    public async Task<IActionResult> CreateSlot([FromBody] CreateSlotRequest request, CancellationToken ct)
    {
        if (!ModelState.IsValid) return BadRequest(ModelState);
        var result = await _service.CreateSlotAsync(request, ResolveActorId(), ct);
        return ToHttpSlot(result);
    }

    [HttpPut("{id:guid}")]
    public async Task<IActionResult> UpdateSlot(Guid id, [FromBody] UpdateSlotRequest request, CancellationToken ct)
    {
        if (!ModelState.IsValid) return BadRequest(ModelState);
        var result = await _service.UpdateSlotAsync(id, request, ResolveActorId(), ct);
        return ToHttpSlot(result);
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> DeleteSlot(Guid id, CancellationToken ct)
    {
        var result = await _service.DeleteSlotAsync(id, ResolveActorId(), ct);
        return result.Status == MerchStatus.Success ? NoContent() : ToHttpSlot(result);
    }

    // ----- AdPlacement -----

    [HttpGet("ads")]
    public async Task<ActionResult<List<AdPlacementResponse>>> ListAds(
        [FromQuery] Guid? campaignId,
        [FromQuery] string? channel,
        CancellationToken ct)
    {
        return Ok(await _service.ListAdsAsync(campaignId, channel, ct));
    }

    [HttpPost("ads")]
    public async Task<IActionResult> CreateAd([FromBody] CreateAdPlacementRequest request, CancellationToken ct)
    {
        if (!ModelState.IsValid) return BadRequest(ModelState);
        var result = await _service.CreateAdAsync(request, ResolveActorId(), ct);
        return ToHttpAd(result);
    }

    [HttpPut("ads/{id:guid}")]
    public async Task<IActionResult> UpdateAd(Guid id, [FromBody] UpdateAdPlacementRequest request, CancellationToken ct)
    {
        if (!ModelState.IsValid) return BadRequest(ModelState);
        var result = await _service.UpdateAdAsync(id, request, ResolveActorId(), ct);
        return ToHttpAd(result);
    }

    [HttpDelete("ads/{id:guid}")]
    public async Task<IActionResult> DeleteAd(Guid id, CancellationToken ct)
    {
        var result = await _service.DeleteAdAsync(id, ResolveActorId(), ct);
        return result.Status == MerchStatus.Success ? NoContent() : ToHttpAd(result);
    }

    private Guid? ResolveActorId()
    {
        var claim = User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value
            ?? User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        return Guid.TryParse(claim, out var id) ? id : null;
    }

    private IActionResult ToHttpSlot(MerchResult<SlotResponse> result) => result.Status switch
    {
        MerchStatus.Success => Ok(result.Payload),
        MerchStatus.NotFound => NotFound(new { error = result.ErrorCode, message = result.Message }),
        MerchStatus.Conflict => Conflict(new { error = result.ErrorCode, message = result.Message }),
        MerchStatus.Validation => BadRequest(new { error = result.ErrorCode, message = result.Message }),
        _ => StatusCode(StatusCodes.Status500InternalServerError)
    };

    private IActionResult ToHttpAd(MerchResult<AdPlacementResponse> result) => result.Status switch
    {
        MerchStatus.Success => Ok(result.Payload),
        MerchStatus.NotFound => NotFound(new { error = result.ErrorCode, message = result.Message }),
        MerchStatus.Conflict => Conflict(new { error = result.ErrorCode, message = result.Message }),
        MerchStatus.Validation => BadRequest(new { error = result.ErrorCode, message = result.Message }),
        _ => StatusCode(StatusCodes.Status500InternalServerError)
    };
}
