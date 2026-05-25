using CartPulse.Api.Models;

namespace CartPulse.Api.Services.Auth;

public interface IAccountLockoutService
{
    int MaxFailedAttempts { get; }
    int LockoutMinutes { get; }
    TimeSpan? GetRemainingLockTime(User user, DateTime nowUtc);
    void RegisterFailedAttempt(User user, DateTime nowUtc);
    void RegisterSuccessfulLogin(User user, DateTime nowUtc);
}

public sealed class AccountLockoutService : IAccountLockoutService
{
    public int MaxFailedAttempts { get; }
    public int LockoutMinutes { get; }

    public AccountLockoutService(IConfiguration configuration)
    {
        MaxFailedAttempts = configuration.GetValue<int?>("PasswordPolicy:MaxFailedAttempts") ?? 5;
        LockoutMinutes = configuration.GetValue<int?>("PasswordPolicy:LockoutMinutes") ?? 15;

        if (MaxFailedAttempts <= 0)
        {
            throw new InvalidOperationException("PasswordPolicy:MaxFailedAttempts must be > 0.");
        }
        if (LockoutMinutes <= 0)
        {
            throw new InvalidOperationException("PasswordPolicy:LockoutMinutes must be > 0.");
        }
    }

    public TimeSpan? GetRemainingLockTime(User user, DateTime nowUtc)
    {
        if (!user.LockedUntilUtc.HasValue)
        {
            return null;
        }
        var remaining = user.LockedUntilUtc.Value - nowUtc;
        return remaining > TimeSpan.Zero ? remaining : null;
    }

    public void RegisterFailedAttempt(User user, DateTime nowUtc)
    {
        if (user.LockedUntilUtc.HasValue && user.LockedUntilUtc.Value <= nowUtc)
        {
            user.LockedUntilUtc = null;
            user.FailedLoginCount = 0;
        }

        user.FailedLoginCount += 1;
        user.UpdatedAtUtc = nowUtc;

        if (user.FailedLoginCount >= MaxFailedAttempts)
        {
            user.LockedUntilUtc = nowUtc.AddMinutes(LockoutMinutes);
        }
    }

    public void RegisterSuccessfulLogin(User user, DateTime nowUtc)
    {
        user.FailedLoginCount = 0;
        user.LockedUntilUtc = null;
        user.LastLoginUtc = nowUtc;
        user.UpdatedAtUtc = nowUtc;
    }
}
