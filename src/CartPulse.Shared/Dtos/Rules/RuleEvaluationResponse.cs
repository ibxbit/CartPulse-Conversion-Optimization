namespace CartPulse.Shared.Dtos.Rules;

public class RuleEvaluationResponse
{
    public int SessionsEvaluated { get; set; }
    public int RulesEvaluated { get; set; }
    public int TagsCreated { get; set; }
    public int TagsRemoved { get; set; }
    public int ProductsRecalculated { get; set; }
}
