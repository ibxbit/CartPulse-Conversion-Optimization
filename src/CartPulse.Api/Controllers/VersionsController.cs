using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using CartPulse.Api.Authorization;
using CartPulse.Api.Services.Versioning;
using CartPulse.Api.Util;
using CartPulse.Shared.Dtos.Versions;
using CartPulse.Shared.Enums;
using Microsoft.AspNetCore.Mvc;

namespace CartPulse.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[RequireRole(UserRole.Admin)]
public sealed class VersionsController : ControllerBase
{
    public const string RevertActionSignature = "versions.revert";

    private readonly IConfigVersionService _versions;
    private readonly IJsonDiffer _differ;
    private readonly ITimeFormatter _time;

    public VersionsController(IConfigVersionService versions, IJsonDiffer differ, ITimeFormatter time)
    {
        _versions = versions;
        _differ = differ;
        _time = time;
    }

    [HttpGet]
    public async Task<ActionResult<List<VersionSummary>>> List(
        [FromQuery] string? entityType,
        [FromQuery] string? entityId,
        [FromQuery] int? take,
        CancellationToken ct)
    {
        var rows = await _versions.ListAsync(entityType, entityId, take ?? 100, ct);
        var response = rows.Select(v => new VersionSummary
        {
            Id = v.Id,
            EntityType = v.EntityType,
            EntityId = v.EntityId,
            ChangedByUserId = v.ChangedByUserId,
            ChangedAtUtc = v.ChangedAtUtc,
            ChangedAtServerLocal = _time.FormatDateAnd12Hour(v.ChangedAtUtc),
            Note = v.Note
        }).ToList();
        return Ok(response);
    }

    [HttpGet("{id:guid}/diff")]
    public async Task<ActionResult<VersionDiffResponse>> Diff(Guid id, CancellationToken ct)
    {
        var pair = await _versions.GetPairAsync(id, ct);
        if (pair is null)
        {
            return NotFound(new { error = "version_not_found" });
        }

        var entries = _differ.Diff(pair.Previous?.PayloadJson, pair.Current.PayloadJson);

        return Ok(new VersionDiffResponse
        {
            CurrentVersionId = pair.Current.Id,
            PreviousVersionId = pair.Previous?.Id,
            EntityType = pair.Current.EntityType,
            EntityId = pair.Current.EntityId,
            Entries = entries.ToList()
        });
    }

    [HttpPost("{id:guid}/revert")]
    [RequiresConfirmation(RevertActionSignature)]
    public async Task<ActionResult<RevertResponse>> Revert(
        Guid id,
        [FromBody] RevertRequest? request,
        CancellationToken ct)
    {
        var actorId = ResolveActorId();
        var outcome = await _versions.RevertAsync(id, actorId, request?.Note, ct);
        if (outcome is null)
        {
            return NotFound(new { error = "version_not_found" });
        }

        return Ok(new RevertResponse
        {
            Applied = outcome.Applied,
            Reason = outcome.Reason,
            NewVersionId = outcome.NewVersionId,
            SourceVersionId = outcome.SourceVersionId,
            EntityType = outcome.EntityType,
            EntityId = outcome.EntityId
        });
    }

    private Guid? ResolveActorId()
    {
        var claim = User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value
            ?? User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        return Guid.TryParse(claim, out var id) ? id : null;
    }
}
