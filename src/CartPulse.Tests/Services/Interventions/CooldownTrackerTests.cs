using CartPulse.Api.Data;
using CartPulse.Api.Models;
using CartPulse.Api.Services.Interventions;
using CartPulse.Shared.Enums;
using CartPulse.Tests.TestHelpers;
using Xunit;

namespace CartPulse.Tests.Services.Interventions;

public class CooldownTrackerTests
{
    private static async Task<Guid> SeedInterventionAsync(AppDbContext ctx)
    {
        var iv = new Intervention
        {
            Name = "test-iv",
            Type = InterventionType.UrgencyMessage,
            Priority = 5,
            CooldownHours = 4,
            Active = true,
            MessageTemplate = "test"
        };
        ctx.Interventions.Add(iv);
        await ctx.SaveChangesAsync();
        return iv.Id;
    }

    [Fact]
    public async Task RecordAndCheck_ReportsCooldown()
    {
        using var f = new DbFactory();
        await using var ctx = f.CreateContext();
        var tracker = new CooldownTracker(ctx);
        // Seed a real Intervention so the InterventionTrigger FK resolves on SQLite.
        var iv = await SeedInterventionAsync(ctx);

        await tracker.RecordTriggerAsync(iv, null, "vis-1", default);
        var status = await tracker.CheckAsync(iv, 4, "vis-1", default);
        Assert.True(status.InCooldown);
        Assert.NotNull(status.CooldownUntilUtc);
    }

    [Fact]
    public async Task Check_NoTrigger_NotInCooldown()
    {
        using var f = new DbFactory();
        await using var ctx = f.CreateContext();
        var tracker = new CooldownTracker(ctx);
        var status = await tracker.CheckAsync(Guid.NewGuid(), 4, "vis-x", default);
        Assert.False(status.InCooldown);
        Assert.Null(status.CooldownUntilUtc);
    }

    [Fact]
    public async Task Check_ZeroCooldown_ShortCircuits()
    {
        using var f = new DbFactory();
        await using var ctx = f.CreateContext();
        var tracker = new CooldownTracker(ctx);
        var status = await tracker.CheckAsync(Guid.NewGuid(), 0, "vis-1", default);
        Assert.False(status.InCooldown);
    }
}
