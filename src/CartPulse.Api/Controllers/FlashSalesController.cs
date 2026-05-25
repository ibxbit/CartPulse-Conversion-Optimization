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
public sealed class FlashSalesController : ControllerBase
{
    private readonly IFlashSaleService _service;

    public FlashSalesController(IFlashSaleService service)
    {
        _service = service;
    }

    [HttpGet]
    public async Task<ActionResult<List<FlashSaleResponse>>> List(
        [FromQuery] Guid? campaignId,
        [FromQuery] bool activeOnly = false,
        CancellationToken ct = default)
    {
        return Ok(await _service.ListAsync(campaignId, activeOnly, ct));
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<FlashSaleResponse>> Get(Guid id, CancellationToken ct)
    {
        var sale = await _service.GetAsync(id, ct);
        if (sale is null) return NotFound(new { error = "flash_sale_not_found" });
        return Ok(sale);
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateFlashSaleRequest request, CancellationToken ct)
    {
        if (!ModelState.IsValid) return BadRequest(ModelState);
        var result = await _service.CreateAsync(request, ResolveActorId(), ct);
        return ToHttp(result, s => CreatedAtAction(nameof(Get), new { id = s.Id }, s));
    }

    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateFlashSaleRequest request, CancellationToken ct)
    {
        if (!ModelState.IsValid) return BadRequest(ModelState);
        var result = await _service.UpdateAsync(id, request, ResolveActorId(), ct);
        return ToHttp(result);
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        var result = await _service.DeleteAsync(id, ResolveActorId(), ct);
        return result.Status == MerchStatus.Success ? NoContent() : ToHttp(result);
    }

    private Guid? ResolveActorId()
    {
        var claim = User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value
            ?? User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        return Guid.TryParse(claim, out var id) ? id : null;
    }

    private IActionResult ToHttp(
        MerchResult<FlashSaleResponse> result,
        Func<FlashSaleResponse, IActionResult>? onSuccess = null) => result.Status switch
    {
        MerchStatus.Success => result.Payload is not null
            ? (onSuccess is not null ? onSuccess(result.Payload) : Ok(result.Payload))
            : Ok(),
        MerchStatus.NotFound => NotFound(new { error = result.ErrorCode, message = result.Message }),
        MerchStatus.Conflict => Conflict(new { error = result.ErrorCode, message = result.Message }),
        MerchStatus.Validation => BadRequest(new { error = result.ErrorCode, message = result.Message }),
        _ => StatusCode(StatusCodes.Status500InternalServerError)
    };
}
