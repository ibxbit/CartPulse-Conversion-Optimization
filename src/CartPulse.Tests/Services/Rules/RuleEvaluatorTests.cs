using CartPulse.Api.Models;
using CartPulse.Api.Services.Rules;
using CartPulse.Shared.Enums;
using Xunit;

namespace CartPulse.Tests.Services.Rules;

public class RuleEvaluatorMatchesTests
{
    [Fact]
    public void And_RequiresAllConfiguredConditions()
    {
        var rule = new AbandonmentRule
        {
            Category = AbandonmentCategory.PriceSensitivity,
            CartValueThreshold = 75m,
            IdleSecondsThreshold = 90,
            PageScope = "checkout",
            Operator = "AND",
            Active = true,
        };
        var session = new Session
        {
            CartValueUsd = 100m,
            PageViews = new List<SessionPageView>
            {
                new() { PageUrl = "/checkout", DwellSeconds = 120 }
            }
        };
        Assert.True(RuleEvaluator.Matches(rule, session));
    }

    [Fact]
    public void And_FailsWhenIdleScopeMismatches()
    {
        var rule = new AbandonmentRule
        {
            CartValueThreshold = 75m,
            IdleSecondsThreshold = 90,
            PageScope = "checkout",
            Operator = "AND",
        };
        var session = new Session
        {
            CartValueUsd = 100m,
            PageViews = new List<SessionPageView>
            {
                new() { PageUrl = "/cart", DwellSeconds = 120 }
            }
        };
        Assert.False(RuleEvaluator.Matches(rule, session));
    }

    [Fact]
    public void Or_FiresOnEitherCondition()
    {
        var rule = new AbandonmentRule
        {
            CartValueThreshold = 75m,
            IdleSecondsThreshold = 90,
            Operator = "OR",
        };
        var session = new Session
        {
            CartValueUsd = 0m,
            PageViews = new List<SessionPageView>
            {
                new() { PageUrl = "/cart", DwellSeconds = 200 }
            }
        };
        Assert.True(RuleEvaluator.Matches(rule, session));
    }
}
