using CartPulse.Api.Models;
using CartPulse.Api.Services.Auth;
using CartPulse.Tests.TestHelpers;
using Xunit;

namespace CartPulse.Tests.Services.Auth;

public class AccountLockoutServiceTests
{
    private static AccountLockoutService Service() => new(TestConfig.Build());

    [Fact]
    public void RegisterFailedAttempt_LocksOnFifthFailure()
    {
        var s = Service();
        var u = new User();
        var now = DateTime.UtcNow;
        for (int i = 1; i < 5; i++)
        {
            s.RegisterFailedAttempt(u, now);
            Assert.Null(u.LockedUntilUtc);
        }
        s.RegisterFailedAttempt(u, now);
        Assert.NotNull(u.LockedUntilUtc);
        Assert.True(u.LockedUntilUtc!.Value > now);
    }

    [Fact]
    public void GetRemainingLockTime_ReturnsNullWhenExpired()
    {
        var s = Service();
        var u = new User { LockedUntilUtc = DateTime.UtcNow.AddMinutes(-5) };
        Assert.Null(s.GetRemainingLockTime(u, DateTime.UtcNow));
    }

    [Fact]
    public void RegisterSuccessfulLogin_ResetsCounters()
    {
        var s = Service();
        var u = new User { FailedLoginCount = 4, LockedUntilUtc = DateTime.UtcNow.AddMinutes(10) };
        s.RegisterSuccessfulLogin(u, DateTime.UtcNow);
        Assert.Equal(0, u.FailedLoginCount);
        Assert.Null(u.LockedUntilUtc);
        Assert.NotNull(u.LastLoginUtc);
    }

    [Fact]
    public void Configuration_IsExposed()
    {
        var s = Service();
        Assert.Equal(5, s.MaxFailedAttempts);
        Assert.Equal(15, s.LockoutMinutes);
    }
}
