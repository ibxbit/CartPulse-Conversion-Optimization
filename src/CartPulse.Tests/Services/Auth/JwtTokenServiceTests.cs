using CartPulse.Api.Models;
using CartPulse.Api.Services.Auth;
using CartPulse.Shared.Enums;
using CartPulse.Tests.TestHelpers;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace CartPulse.Tests.Services.Auth;

public class JwtTokenServiceTests
{
    [Fact]
    public void Issue_ProducesUniqueJtisAndExpiry()
    {
        var svc = new JwtTokenService(TestConfig.Build());
        var u = new User { Id = Guid.NewGuid(), Username = "alice", Role = UserRole.Admin };

        var t1 = svc.Issue(u);
        var t2 = svc.Issue(u);
        Assert.NotEqual(t1.Jti, t2.Jti);
        Assert.True(t1.ExpiresUtc > DateTime.UtcNow);
        Assert.False(string.IsNullOrEmpty(t1.Token));
    }

    [Fact]
    public void Revoke_FlagsTheJti()
    {
        var svc = new JwtTokenService(TestConfig.Build());
        var u = new User { Id = Guid.NewGuid(), Username = "bob", Role = UserRole.Analyst };
        var t = svc.Issue(u);
        Assert.False(svc.IsRevoked(t.Jti));
        svc.Revoke(t.Jti, t.ExpiresUtc);
        Assert.True(svc.IsRevoked(t.Jti));
    }

    [Fact]
    public void MissingSecret_Throws()
    {
        var bad = new Microsoft.Extensions.Configuration.ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Jwt:Secret"] = "" })
            .Build();
        Assert.Throws<InvalidOperationException>(() => new JwtTokenService(bad));
    }
}
