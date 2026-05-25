using CartPulse.Api.Data;
using CartPulse.Api.Models;
using CartPulse.Api.Security;
using CartPulse.Shared.Dtos.Auth;
using Microsoft.EntityFrameworkCore;

namespace CartPulse.Api.Services.Auth;

public enum AuthStatus
{
    Success = 0,
    InvalidCredentials = 1,
    Locked = 2,
    Inactive = 3
}

public sealed record AuthResult(
    AuthStatus Status,
    LoginResponse? Response = null,
    int? RemainingLockSeconds = null);

public interface IAuthService
{
    Task<AuthResult> LoginAsync(LoginRequest request, string? ipAddress, CancellationToken ct);
    Task LogoutAsync(string jti, DateTime tokenExpiresUtc, CancellationToken ct);
}

public sealed class AuthService : IAuthService
{
    private readonly AppDbContext _db;
    private readonly IPasswordHasher _hasher;
    private readonly IAccountLockoutService _lockout;
    private readonly IJwtTokenService _tokens;

    public AuthService(
        AppDbContext db,
        IPasswordHasher hasher,
        IAccountLockoutService lockout,
        IJwtTokenService tokens)
    {
        _db = db;
        _hasher = hasher;
        _lockout = lockout;
        _tokens = tokens;
    }

    public async Task<AuthResult> LoginAsync(LoginRequest request, string? ipAddress, CancellationToken ct)
    {
        var nowUtc = DateTime.UtcNow;
        var attempt = new LoginAttempt
        {
            AttemptedUsername = request.Username,
            AttemptedAtUtc = nowUtc,
            IpAddress = ipAddress
        };

        var user = await _db.Users.FirstOrDefaultAsync(u => u.Username == request.Username, ct);

        if (user is null)
        {
            attempt.Success = false;
            attempt.FailureReason = "user_not_found";
            _db.LoginAttempts.Add(attempt);
            await _db.SaveChangesAsync(ct);
            return new AuthResult(AuthStatus.InvalidCredentials);
        }

        attempt.UserId = user.Id;

        var remainingLock = _lockout.GetRemainingLockTime(user, nowUtc);
        if (remainingLock.HasValue)
        {
            attempt.Success = false;
            attempt.FailureReason = "account_locked";
            _db.LoginAttempts.Add(attempt);
            await _db.SaveChangesAsync(ct);
            return new AuthResult(
                AuthStatus.Locked,
                RemainingLockSeconds: (int)Math.Ceiling(remainingLock.Value.TotalSeconds));
        }

        if (!user.IsActive)
        {
            attempt.Success = false;
            attempt.FailureReason = "user_inactive";
            _db.LoginAttempts.Add(attempt);
            await _db.SaveChangesAsync(ct);
            return new AuthResult(AuthStatus.Inactive);
        }

        var passwordOk = _hasher.Verify(request.Password, user.PasswordHash);
        if (!passwordOk)
        {
            _lockout.RegisterFailedAttempt(user, nowUtc);
            attempt.Success = false;
            attempt.FailureReason = "invalid_password";
            _db.LoginAttempts.Add(attempt);
            await _db.SaveChangesAsync(ct);

            var nowLock = _lockout.GetRemainingLockTime(user, nowUtc);
            if (nowLock.HasValue)
            {
                return new AuthResult(
                    AuthStatus.Locked,
                    RemainingLockSeconds: (int)Math.Ceiling(nowLock.Value.TotalSeconds));
            }
            return new AuthResult(AuthStatus.InvalidCredentials);
        }

        _lockout.RegisterSuccessfulLogin(user, nowUtc);
        attempt.Success = true;
        _db.LoginAttempts.Add(attempt);

        var issued = _tokens.Issue(user);
        await _db.SaveChangesAsync(ct);

        var response = new LoginResponse
        {
            Token = issued.Token,
            ExpiresUtc = issued.ExpiresUtc,
            UserId = user.Id,
            Username = user.Username,
            Role = user.Role
        };
        return new AuthResult(AuthStatus.Success, Response: response);
    }

    public Task LogoutAsync(string jti, DateTime tokenExpiresUtc, CancellationToken ct)
    {
        if (!string.IsNullOrEmpty(jti))
        {
            _tokens.Revoke(jti, tokenExpiresUtc);
        }
        return Task.CompletedTask;
    }
}
