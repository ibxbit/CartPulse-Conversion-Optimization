using CartPulse.Api.Services.Versioning;
using Xunit;

namespace CartPulse.Tests.Services.Versioning;

public class JsonDifferTests
{
    [Fact]
    public void Diff_DetectsAdditionsRemovalsChanges()
    {
        var d = new JsonDiffer();
        var before = "{\"a\":1,\"b\":\"x\",\"c\":[1,2]}";
        var after  = "{\"a\":2,\"c\":[1,2,3],\"d\":true}";
        var entries = d.Diff(before, after);
        Assert.Contains(entries, e => e.Path == "$.a" && e.Op == "changed");
        Assert.Contains(entries, e => e.Path == "$.b" && e.Op == "removed");
        Assert.Contains(entries, e => e.Path == "$.d" && e.Op == "added");
        Assert.Contains(entries, e => e.Path == "$.c[2]" && e.Op == "added");
    }

    [Fact]
    public void Diff_NoChanges_ProducesEmpty()
    {
        var d = new JsonDiffer();
        Assert.Empty(d.Diff("{\"a\":1}", "{\"a\":1}"));
    }

    [Fact]
    public void Diff_HandlesNullSide()
    {
        var d = new JsonDiffer();
        var entries = d.Diff(null, "{\"a\":1}");
        Assert.Single(entries);
        Assert.Equal("added", entries[0].Op);
    }
}
