using CartPulse.Api.Services.Versioning;
using CartPulse.Tests.TestHelpers;
using Xunit;

namespace CartPulse.Tests.Services.Versioning;

public class ConfigVersionServiceTests
{
    [Fact]
    public async Task Snapshot_ListAndDiffPair()
    {
        using var f = new DbFactory();
        await using var ctx = f.CreateContext();
        var svc = new ConfigVersionService(ctx, Array.Empty<IConfigEntityReverter>());

        await svc.SnapshotAsync("Campaign", "abc", "{\"a\":1}", null, "first");
        await svc.SnapshotAsync("Campaign", "abc", "{\"a\":2}", null, "second");

        var list = await svc.ListAsync("Campaign", "abc", 10, default);
        Assert.Equal(2, list.Count);

        var pair = await svc.GetPairAsync(list[0].Id, default);
        Assert.NotNull(pair);
        Assert.NotNull(pair!.Previous);
    }

    [Fact]
    public async Task Revert_ReportsNoReverterIfUnregistered()
    {
        using var f = new DbFactory();
        await using var ctx = f.CreateContext();
        var svc = new ConfigVersionService(ctx, Array.Empty<IConfigEntityReverter>());
        var snap = await svc.SnapshotAsync("Coupon", "code-1", "{\"x\":1}", null, "init");
        var outcome = await svc.RevertAsync(snap.Id, null, "test", default);
        Assert.NotNull(outcome);
        Assert.False(outcome!.Applied);
        Assert.Equal("no_reverter_registered", outcome.Reason);
    }
}
