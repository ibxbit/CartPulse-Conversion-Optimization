using CartPulse.Api.Security;
using CartPulse.Tests.TestHelpers;
using Xunit;

namespace CartPulse.Tests.Security;

public class PasswordHasherTests
{
    [Fact]
    public void Hash_Verify_RoundTrips()
    {
        var hasher = new PasswordHasher(TestConfig.Build());
        var hash = hasher.Hash("Pa$$w0rd!");
        Assert.NotEmpty(hash);
        Assert.True(hasher.Verify("Pa$$w0rd!", hash));
        Assert.False(hasher.Verify("wrong", hash));
    }

    [Fact]
    public void Verify_RejectsEmptyInputs()
    {
        var hasher = new PasswordHasher(TestConfig.Build());
        Assert.False(hasher.Verify("", "doesn't-matter"));
        Assert.False(hasher.Verify("password", ""));
        Assert.False(hasher.Verify("password", "not-a-bcrypt-hash"));
    }

    [Fact]
    public void Hash_RejectsEmpty()
    {
        var hasher = new PasswordHasher(TestConfig.Build());
        Assert.Throws<ArgumentException>(() => hasher.Hash(""));
    }
}
