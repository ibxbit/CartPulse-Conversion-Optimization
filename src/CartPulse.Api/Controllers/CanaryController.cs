using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using CartPulse.Api.Authorization;
using CartPulse.Api.Data;
using CartPulse.Api.Models;
using CartPulse.Api.Services.Canary;
using CartPulse.Shared.Dtos.Canary;
using CartPulse.Shared.Enums;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CartPulse.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[RequireRole(UserRole.Admin)]
public sealed class CanaryController : ControllerBase
{
    public const string RollbackActionSignature = "canary.rollback";

    private readonly AppDbContext _db;
    private readonly ICanaryEvaluator _evaluator;

    public CanaryController(AppDbContext db, ICanaryEvaluator evaluator)
    {
        _db = db;
        _evaluator = evaluator;
    }

    [HttpGet]
    public async Task<ActionResult<List<CanaryConfigResponse>>> List(
        [FromQuery] string? entityType,
        [FromQuery] bool? activeOnly,
        CancellationToken ct)
    {
        var q = _db.CanaryConfigs.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(entityType)) q = q.Where(c => c.EntityType == entityType);
        if (activeOnly == true) q = q.Where(c => c.IsActive);
        var rows = await q.OrderBy(c => c.EntityType).ThenBy(c => c.EntityId).ToListAsync(ct);
        return Ok(rows.Select(Map).ToList());
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<CanaryConfigResponse>> Get(Guid id, CancellationToken ct)
    {
        var config = await _db.CanaryConfigs.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, ct);
        if (config is null) return NotFound(new { error = "canary_not_found" });
        return Ok(Map(config));
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateCanaryConfigRequest request, CancellationToken ct)
    {
        if (!ModelState.IsValid) return BadRequest(ModelState);

        var entityType = request.EntityType.Trim();
        var entityId = request.EntityId.Trim();
        if (await _db.CanaryConfigs.AnyAsync(c => c.EntityType == entityType && c.EntityId == entityId, ct))
        {
            return Conflict(new { error = "canary_exists", message = "A canary config already exists for this entity." });
        }

        var nowUtc = DateTime.UtcNow;
        var config = new CanaryConfig
        {
            EntityType = entityType,
            EntityId = entityId,
            Percentage = request.Percentage,
            SuccessThreshold = request.SuccessThreshold,
            IsActive = request.IsActive,
            CreatedAtUtc = nowUtc,
            UpdatedAtUtc = nowUtc
        };
        _db.CanaryConfigs.Add(config);
        await _db.SaveChangesAsync(ct);
        return CreatedAtAction(nameof(Get), new { id = config.Id }, Map(config));
    }

    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateCanaryConfigRequest request, CancellationToken ct)
    {
        if (!ModelState.IsValid) return BadRequest(ModelState);
        var config = await _db.CanaryConfigs.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (config is null) return NotFound(new { error = "canary_not_found" });

        config.Percentage = request.Percentage;
        config.SuccessThreshold = request.SuccessThreshold;
        config.IsActive = request.IsActive;
        config.UpdatedAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);
        return Ok(Map(config));
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        var config = await _db.CanaryConfigs.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (config is null) return NotFound(new { error = "canary_not_found" });
        _db.CanaryConfigs.Remove(config);
        await _db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpPost("{id:guid}/start")]
    public async Task<IActionResult> Start(Guid id, CancellationToken ct)
        => await SetActiveAsync(id, true, ct);

    [HttpPost("{id:guid}/stop")]
    public async Task<IActionResult> Stop(Guid id, CancellationToken ct)
        => await SetActiveAsync(id, false, ct);

    [HttpPut("{id:guid}/percentage")]
    public async Task<IActionResult> SetPercentage(Guid id, [FromBody] SetPercentageRequest request, CancellationToken ct)
    {
        if (!ModelState.IsValid) return BadRequest(ModelState);
        var config = await _db.CanaryConfigs.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (config is null) return NotFound(new { error = "canary_not_found" });
        config.Percentage = request.Percentage;
        config.UpdatedAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);
        return Ok(Map(config));
    }

    [HttpPost("{id:guid}/evaluate")]
    public async Task<ActionResult<CanaryEvaluationResponse>> Evaluate(Guid id, CancellationToken ct)
    {
        var result = await _evaluator.EvaluateAsync(id, ct);
        if (result is null) return NotFound(new { error = "canary_not_found" });
        return Ok(result);
    }

    [HttpPost("{id:guid}/rollback")]
    [RequiresConfirmation(RollbackActionSignature)]
    public async Task<ActionResult<CanaryRollbackResponse>> Rollback(
        Guid id,
        [FromQuery] string? note,
        CancellationToken ct)
    {
        var actorId = ResolveActorId();
        var result = await _evaluator.RollbackAsync(id, actorId, note, ct);
        if (!result.Applied && result.Reason == "canary_not_found")
        {
            return NotFound(result);
        }
        return Ok(result);
    }

    private async Task<IActionResult> SetActiveAsync(Guid id, bool active, CancellationToken ct)
    {
        var config = await _db.CanaryConfigs.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (config is null) return NotFound(new { error = "canary_not_found" });
        config.IsActive = active;
        config.UpdatedAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);
        return Ok(Map(config));
    }

    private Guid? ResolveActorId()
    {
        var claim = User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value
            ?? User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        return Guid.TryParse(claim, out var id) ? id : null;
    }

    private static CanaryConfigResponse Map(CanaryConfig c) => new()
    {
        Id = c.Id,
        EntityType = c.EntityType,
        EntityId = c.EntityId,
        Percentage = c.Percentage,
        SuccessThreshold = c.SuccessThreshold,
        IsActive = c.IsActive,
        CreatedAtUtc = c.CreatedAtUtc,
        UpdatedAtUtc = c.UpdatedAtUtc
    };
}
