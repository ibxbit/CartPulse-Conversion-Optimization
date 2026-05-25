using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using CartPulse.Api.Authorization;
using CartPulse.Api.Services.Coupons;
using CartPulse.Shared.Dtos.Coupons;
using CartPulse.Shared.Enums;
using Microsoft.AspNetCore.Mvc;

namespace CartPulse.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[RequireRole(UserRole.Admin)]
public sealed class CouponsController : ControllerBase
{
    private readonly ICouponService _service;

    public CouponsController(ICouponService service)
    {
        _service = service;
    }

    [HttpGet]
    public async Task<ActionResult<List<CouponResponse>>> List(
        [FromQuery] Guid? campaignId,
        [FromQuery] bool? activeOnly,
        CancellationToken ct)
    {
        return Ok(await _service.ListAsync(campaignId, activeOnly, ct));
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<CouponResponse>> Get(Guid id, CancellationToken ct)
    {
        var coupon = await _service.GetAsync(id, ct);
        if (coupon is null) return NotFound(new { error = "coupon_not_found" });
        return Ok(coupon);
    }

    [HttpGet("by-code/{code}")]
    public async Task<ActionResult<CouponResponse>> GetByCode(string code, CancellationToken ct)
    {
        var coupon = await _service.GetByCodeAsync(code, ct);
        if (coupon is null) return NotFound(new { error = "coupon_not_found" });
        return Ok(coupon);
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateCouponRequest request, CancellationToken ct)
    {
        if (!ModelState.IsValid) return BadRequest(ModelState);
        var result = await _service.CreateAsync(request, ResolveActorId(), ct);
        return ToHttp(result, c => CreatedAtAction(nameof(Get), new { id = c.Id }, c));
    }

    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateCouponRequest request, CancellationToken ct)
    {
        if (!ModelState.IsValid) return BadRequest(ModelState);
        var result = await _service.UpdateAsync(id, request, ResolveActorId(), ct);
        return ToHttp(result);
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        var result = await _service.DeleteAsync(id, ResolveActorId(), ct);
        return result.Status == CouponOpStatus.Success ? NoContent() : ToHttp(result);
    }

    [HttpPost("{code}/redeem")]
    public async Task<ActionResult<CouponRedeemResponse>> Redeem(
        string code,
        [FromBody] CouponRedeemRequest request,
        CancellationToken ct)
    {
        if (!ModelState.IsValid) return BadRequest(ModelState);
        var response = await _service.RedeemAsync(code, request, ct);
        return response.Success ? Ok(response) : UnprocessableEntity(response);
    }

    private Guid? ResolveActorId()
    {
        var claim = User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value
            ?? User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        return Guid.TryParse(claim, out var id) ? id : null;
    }

    private IActionResult ToHttp(
        CouponOpResult result,
        Func<CouponResponse, IActionResult>? onSuccess = null) => result.Status switch
    {
        CouponOpStatus.Success => result.Payload is not null
            ? (onSuccess is not null ? onSuccess(result.Payload) : Ok(result.Payload))
            : Ok(),
        CouponOpStatus.NotFound => NotFound(new { error = result.ErrorCode, message = result.Message }),
        CouponOpStatus.Conflict => Conflict(new { error = result.ErrorCode, message = result.Message }),
        CouponOpStatus.Validation => BadRequest(new { error = result.ErrorCode, message = result.Message }),
        _ => StatusCode(StatusCodes.Status500InternalServerError)
    };
}
