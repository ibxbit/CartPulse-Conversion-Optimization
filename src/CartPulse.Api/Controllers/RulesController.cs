using CartPulse.Api.Authorization;
using CartPulse.Api.Services.Rules;
using CartPulse.Shared.Dtos.Rules;
using CartPulse.Shared.Enums;
using Microsoft.AspNetCore.Mvc;

namespace CartPulse.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[RequireRole(UserRole.Admin)]
public sealed class RulesController : ControllerBase
{
    public const string BulkDeleteActionSignature = "rules.bulk-delete";

    private readonly IAbandonmentRuleService _rules;
    private readonly IRuleEvaluator _evaluator;

    public RulesController(IAbandonmentRuleService rules, IRuleEvaluator evaluator)
    {
        _rules = rules;
        _evaluator = evaluator;
    }

    [HttpGet]
    public async Task<ActionResult<List<RuleResponse>>> List(
        [FromQuery] AbandonmentCategory? category,
        [FromQuery] bool? activeOnly,
        CancellationToken ct)
    {
        return Ok(await _rules.ListAsync(category, activeOnly, ct));
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<RuleResponse>> Get(Guid id, CancellationToken ct)
    {
        var rule = await _rules.GetAsync(id, ct);
        if (rule is null) return NotFound(new { error = "rule_not_found" });
        return Ok(rule);
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateRuleRequest request, CancellationToken ct)
    {
        if (!ModelState.IsValid) return BadRequest(ModelState);
        var result = await _rules.CreateAsync(request, ct);
        return ToHttp(result, r => CreatedAtAction(nameof(Get), new { id = r.Id }, r));
    }

    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateRuleRequest request, CancellationToken ct)
    {
        if (!ModelState.IsValid) return BadRequest(ModelState);
        var result = await _rules.UpdateAsync(id, request, ct);
        return ToHttp(result);
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        var result = await _rules.DeleteAsync(id, ct);
        return ToHttp(result, _ => NoContent(), onSuccessNoBody: NoContent());
    }

    public sealed class BulkDeleteRequestBody
    {
        public List<Guid> RuleIds { get; set; } = new();
    }

    [HttpPost("bulk-delete")]
    [RequiresConfirmation(BulkDeleteActionSignature)]
    public async Task<IActionResult> BulkDelete([FromBody] BulkDeleteRulesRequest request, CancellationToken ct)
    {
        if (request is null || request.RuleIds.Count == 0)
        {
            return BadRequest(new { error = "rule_ids_required" });
        }
        var deleted = await _rules.BulkDeleteAsync(request.RuleIds, ct);
        return Ok(new { deleted });
    }

    [HttpPost("evaluate")]
    public async Task<ActionResult<RuleEvaluationResponse>> Evaluate(CancellationToken ct)
    {
        var result = await _evaluator.EvaluateAllAsync(ct);
        return Ok(result);
    }

    private IActionResult ToHttp(
        RuleOperationResult result,
        Func<RuleResponse, IActionResult>? onSuccess = null,
        IActionResult? onSuccessNoBody = null)
    {
        return result.Status switch
        {
            RuleOperationStatus.Success => result.Rule is not null
                ? (onSuccess is not null ? onSuccess(result.Rule) : Ok(result.Rule))
                : (onSuccessNoBody ?? Ok()),
            RuleOperationStatus.NotFound => NotFound(new { error = result.ErrorCode, message = result.Message }),
            RuleOperationStatus.Conflict => Conflict(new { error = result.ErrorCode, message = result.Message }),
            RuleOperationStatus.Validation => BadRequest(new { error = result.ErrorCode, message = result.Message }),
            _ => StatusCode(StatusCodes.Status500InternalServerError)
        };
    }
}
