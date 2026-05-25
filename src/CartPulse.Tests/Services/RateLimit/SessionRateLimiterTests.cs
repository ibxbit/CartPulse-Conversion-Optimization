using CartPulse.Api.Data;
using CartPulse.Api.Services.RateLimit;
using CartPulse.Tests.TestHelpers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace CartPulse.Tests.Services.RateLimit;

public class SessionRateLimiterTests
{
    private static SessionRateLimiter Build(out IServiceScopeFactory scopeFactory)
    {
        // Build a minimal IServiceProvider that returns a fresh AppDbContext on demand.
        var f = new DbFactory();
        var services = new ServiceCollection();
        services.AddSingleton(sp => f);
        services.AddScoped<AppDbContext>(sp =>
        {
            var df = sp.GetRequiredService<DbFactory>();
            return df.CreateContext();
        });
        var provider = services.BuildServiceProvider();
        scopeFactory = provider.GetRequiredService<IServiceScopeFactory>();
        return new SessionRateLimiter(TestConfig.Build(), scopeFactory);
    }

    [Fact]
    public void Allows_UnderCap()
    {
        var limiter = Build(out _);
        var now = DateTime.UtcNow;
        for (int i = 0; i < 10; i++)
        {
            var d = limiter.Check("session-A", now);
            Assert.True(d.Allowed);
            Assert.True(d.Used <= 10);
        }
    }

    [Fact]
    public void Blocks_AtCap()
    {
        var limiter = Build(out _);
        var now = DateTime.UtcNow;
        for (int i = 0; i < 120; i++) limiter.Check("session-B", now);
        var d = limiter.Check("session-B", now);
        Assert.False(d.Allowed);
        Assert.NotNull(d.RetryAfter);
    }
}
