using CartPulse.Api.Services.Rules;
using CartPulse.Shared.Dtos.Rules;
using CartPulse.Shared.Enums;
using CartPulse.Tests.TestHelpers;
using Xunit;

namespace CartPulse.Tests.Services.Rules;

public class AbandonmentRuleServiceTests
{
    private static CreateRuleRequest NewRule(string name) => new()
    {
        Name = name,
        Category = AbandonmentCategory.PriceSensitivity,
        CartValueThreshold = 75,
        Operator = "AND",
        Active = true,
    };

    [Fact]
    public async Task Create_RejectsRuleWithNoThresholds()
    {
        using var f = new DbFactory();
        await using var ctx = f.CreateContext();
        var svc = new AbandonmentRuleService(ctx);
        var req = new CreateRuleRequest { Name = "r", Category = AbandonmentCategory.DistractionExit, Operator = "AND" };
        var result = await svc.CreateAsync(req, default);
        Assert.Equal(RuleOperationStatus.Validation, result.Status);
        Assert.Equal("missing_threshold", result.ErrorCode);
    }

    [Fact]
    public async Task Create_EnforcesActiveCap()
    {
        using var f = new DbFactory();
        await using var ctx = f.CreateContext();
        var svc = new AbandonmentRuleService(ctx);
        for (int i = 0; i < IAbandonmentRuleService.MaxActiveRules; i++)
        {
            var r = await svc.CreateAsync(NewRule($"r{i}"), default);
            Assert.Equal(RuleOperationStatus.Success, r.Status);
        }
        var overflow = await svc.CreateAsync(NewRule("rOver"), default);
        Assert.Equal(RuleOperationStatus.Conflict, overflow.Status);
        Assert.Equal("rule_cap_reached", overflow.ErrorCode);
    }

    [Fact]
    public async Task BulkDelete_RemovesRequestedIds()
    {
        using var f = new DbFactory();
        await using var ctx = f.CreateContext();
        var svc = new AbandonmentRuleService(ctx);
        var ids = new List<Guid>();
        for (int i = 0; i < 3; i++)
        {
            var r = await svc.CreateAsync(NewRule($"r{i}"), default);
            ids.Add(r.Rule!.Id);
        }
        var deleted = await svc.BulkDeleteAsync(ids, default);
        Assert.Equal(3, deleted);
        var rest = await svc.ListAsync(null, null, default);
        Assert.Empty(rest);
    }
}
