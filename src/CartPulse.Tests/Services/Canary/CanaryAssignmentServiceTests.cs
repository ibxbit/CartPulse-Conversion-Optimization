using CartPulse.Api.Models;
using CartPulse.Api.Services.Canary;
using CartPulse.Tests.TestHelpers;
using Xunit;

namespace CartPulse.Tests.Services.Canary;

public class CanaryAssignmentServiceTests
{
    [Fact]
    public async Task NoConfig_ReturnsHasActiveFalse()
    {
        using var f = new DbFactory();
        await using var ctx = f.CreateContext();
        var svc = new CanaryAssignmentService(ctx);
        var result = await svc.ResolveAsync("Intervention", Guid.NewGuid().ToString(), "v", default);
        Assert.False(result.HasActiveCanary);
        Assert.False(result.InCanary);
    }

    [Fact]
    public async Task ActiveConfig_StickyAssignment()
    {
        using var f = new DbFactory();
        await using var ctx = f.CreateContext();

        var canary = new CanaryConfig
        {
            EntityType = "Intervention",
            EntityId = Guid.NewGuid().ToString(),
            Percentage = 100, // ensure visitor lands in canary
            SuccessThreshold = 0.5m,
            IsActive = true,
        };
        ctx.CanaryConfigs.Add(canary);
        await ctx.SaveChangesAsync();

        var svc = new CanaryAssignmentService(ctx);
        var first = await svc.ResolveAsync(canary.EntityType, canary.EntityId, "vis-A", default);
        var again = await svc.ResolveAsync(canary.EntityType, canary.EntityId, "vis-A", default);
        Assert.True(first.HasActiveCanary);
        Assert.True(first.InCanary);
        Assert.Equal(first.AssignmentId, again.AssignmentId);
    }

    [Fact]
    public async Task ZeroPercent_PutsAllVisitorsInControl()
    {
        using var f = new DbFactory();
        await using var ctx = f.CreateContext();
        var canary = new CanaryConfig
        {
            EntityType = "Intervention",
            EntityId = Guid.NewGuid().ToString(),
            Percentage = 0,
            SuccessThreshold = 0.5m,
            IsActive = true,
        };
        ctx.CanaryConfigs.Add(canary);
        await ctx.SaveChangesAsync();

        var svc = new CanaryAssignmentService(ctx);
        var r = await svc.ResolveAsync(canary.EntityType, canary.EntityId, "vis-X", default);
        Assert.True(r.HasActiveCanary);
        Assert.False(r.InCanary);
    }
}
