using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using CartPulse.Api.Authorization;
using CartPulse.Api.Services.Interventions;
using CartPulse.Shared.Dtos.Interventions;
using CartPulse.Shared.Enums;
using Microsoft.AspNetCore.Mvc;

namespace CartPulse.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[RequireRole(UserRole.Admin)]
public sealed class InterventionsController : ControllerBase
{
    private readonly IInterventionService _service;

    public InterventionsController(IInterventionService service)
    {
        _service = service;
    }

    [HttpGet]
    public async Task<ActionResult<List<InterventionResponse>>> List(
        [FromQuery] InterventionType? type,
        [FromQuery] bool? activeOnly,
        CancellationToken ct)
    {
        return Ok(await _service.ListAsync(type, activeOnly, ct));
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<InterventionResponse>> Get(Guid id, CancellationToken ct)
    {
        var item = await _service.GetAsync(id, ct);
        if (item is null) return NotFound(new { error = "intervention_not_found" });
        return Ok(item);
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateInterventionRequest request, CancellationToken ct)
    {
        if (!ModelState.IsValid) return BadRequest(ModelState);
        var result = await _service.CreateAsync(request, ResolveActorId(), ct);
        return ToHttp(result, i => CreatedAtAction(nameof(Get), new { id = i.Id }, i));
    }

    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateInterventionRequest request, CancellationToken ct)
    {
        if (!ModelState.IsValid) return BadRequest(ModelState);
        var result = await _service.UpdateAsync(id, request, ResolveActorId(), ct);
        return ToHttp(result);
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        var result = await _service.DeleteAsync(id, ResolveActorId(), ct);
        return result.Status == InterventionStatus.Success ? NoContent() : ToHttp(result);
    }

    [HttpPost("{id:guid}/preview")]
    public async Task<ActionResult<InterventionPreviewResponse>> Preview(
        Guid id,
        [FromBody] InterventionPreviewRequest request,
        CancellationToken ct)
    {
        if (!ModelState.IsValid) return BadRequest(ModelState);
        var response = await _service.PreviewAsync(id, request, ct);
        return response.Status == "not_found" ? NotFound(response) : Ok(response);
    }

    private Guid? ResolveActorId()
    {
        var claim = User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value
            ?? User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        return Guid.TryParse(claim, out var id) ? id : null;
    }

    private IActionResult ToHttp(
        InterventionResult result,
        Func<InterventionResponse, IActionResult>? onSuccess = null) => result.Status switch
    {
        InterventionStatus.Success => result.Payload is not null
            ? (onSuccess is not null ? onSuccess(result.Payload) : Ok(result.Payload))
            : Ok(),
        InterventionStatus.NotFound => NotFound(new { error = result.ErrorCode, message = result.Message }),
        InterventionStatus.Conflict => Conflict(new { error = result.ErrorCode, message = result.Message }),
        InterventionStatus.Validation => BadRequest(new { error = result.ErrorCode, message = result.Message }),
        _ => StatusCode(StatusCodes.Status500InternalServerError)
    };
}
