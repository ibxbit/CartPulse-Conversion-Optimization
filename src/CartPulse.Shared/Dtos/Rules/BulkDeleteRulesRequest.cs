using System.ComponentModel.DataAnnotations;

namespace CartPulse.Shared.Dtos.Rules;

public class BulkDeleteRulesRequest
{
    // The controller (`RulesController.BulkDelete`) returns the explicit
    // `{"error":"rule_ids_required"}` envelope when this list is empty, so
    // we deliberately do NOT decorate it with `[MinLength(1)]` here: that
    // attribute would short-circuit at the model-validation layer and
    // return ASP.NET's generic ValidationProblemDetails shape, hiding the
    // stable error code the API contract advertises.
    [Required]
    public List<Guid> RuleIds { get; set; } = new();
}
