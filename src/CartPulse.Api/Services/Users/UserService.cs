using CartPulse.Api.Data;
using CartPulse.Api.Models;
using CartPulse.Api.Security;
using CartPulse.Shared.Dtos.Users;
using CartPulse.Shared.Enums;
using Microsoft.EntityFrameworkCore;

namespace CartPulse.Api.Services.Users;

public enum UserOperationStatus
{
    Success = 0,
    NotFound = 1,
    Conflict = 2,
    Validation = 3,
    Forbidden = 4
}

public sealed record UserOperationResult(
    UserOperationStatus Status,
    string? ErrorCode = null,
    string? Message = null,
    UserResponse? User = null);

public interface IUserService
{
    public const int MaxActiveUsers = 50;

    Task<List<UserResponse>> ListAsync(CancellationToken ct);
    Task<UserOperationResult> CreateAsync(CreateUserRequest request, CancellationToken ct);
    Task<UserOperationResult> UpdateRoleAsync(Guid id, UserRole role, CancellationToken ct);
    Task<UserOperationResult> ResetPasswordAsync(Guid id, string newPassword, CancellationToken ct);
    Task<UserOperationResult> DeactivateAsync(Guid id, CancellationToken ct);
}

public sealed class UserService : IUserService
{
    private readonly AppDbContext _db;
    private readonly IPasswordHasher _hasher;
    private readonly int _minPasswordLength;

    public UserService(AppDbContext db, IPasswordHasher hasher, IConfiguration configuration)
    {
        _db = db;
        _hasher = hasher;
        _minPasswordLength = configuration.GetValue<int?>("PasswordPolicy:MinLength") ?? 10;
    }

    public async Task<List<UserResponse>> ListAsync(CancellationToken ct)
    {
        return await _db.Users
            .AsNoTracking()
            .OrderBy(u => u.Username)
            .Select(u => Map(u))
            .ToListAsync(ct);
    }

    public async Task<UserOperationResult> CreateAsync(CreateUserRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Username))
        {
            return new UserOperationResult(UserOperationStatus.Validation, "username_required", "Username is required.");
        }
        if (request.Password.Length < _minPasswordLength)
        {
            return new UserOperationResult(
                UserOperationStatus.Validation,
                "password_too_short",
                $"Password must be at least {_minPasswordLength} characters.");
        }

        var activeCount = await _db.Users.CountAsync(u => u.IsActive, ct);
        if (activeCount >= IUserService.MaxActiveUsers)
        {
            return new UserOperationResult(
                UserOperationStatus.Conflict,
                "user_cap_reached",
                $"Maximum of {IUserService.MaxActiveUsers} active user accounts reached. Deactivate a user before creating another.");
        }

        var usernameTaken = await _db.Users.AnyAsync(u => u.Username == request.Username, ct);
        if (usernameTaken)
        {
            return new UserOperationResult(
                UserOperationStatus.Conflict,
                "username_taken",
                "A user with that username already exists.");
        }

        var user = new User
        {
            Username = request.Username.Trim(),
            PasswordHash = _hasher.Hash(request.Password),
            Role = request.Role,
            IsActive = true
        };

        _db.Users.Add(user);
        await _db.SaveChangesAsync(ct);

        return new UserOperationResult(UserOperationStatus.Success, User: Map(user));
    }

    public async Task<UserOperationResult> UpdateRoleAsync(Guid id, UserRole role, CancellationToken ct)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == id, ct);
        if (user is null)
        {
            return new UserOperationResult(UserOperationStatus.NotFound, "user_not_found");
        }

        if (user.Role == UserRole.Admin && role != UserRole.Admin)
        {
            var otherAdmins = await _db.Users.CountAsync(
                u => u.Role == UserRole.Admin && u.IsActive && u.Id != id,
                ct);
            if (otherAdmins == 0)
            {
                return new UserOperationResult(
                    UserOperationStatus.Forbidden,
                    "last_admin_protected",
                    "Cannot demote the last active administrator.");
            }
        }

        user.Role = role;
        user.UpdatedAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);

        return new UserOperationResult(UserOperationStatus.Success, User: Map(user));
    }

    public async Task<UserOperationResult> ResetPasswordAsync(Guid id, string newPassword, CancellationToken ct)
    {
        if (newPassword is null || newPassword.Length < _minPasswordLength)
        {
            return new UserOperationResult(
                UserOperationStatus.Validation,
                "password_too_short",
                $"Password must be at least {_minPasswordLength} characters.");
        }

        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == id, ct);
        if (user is null)
        {
            return new UserOperationResult(UserOperationStatus.NotFound, "user_not_found");
        }

        user.PasswordHash = _hasher.Hash(newPassword);
        user.FailedLoginCount = 0;
        user.LockedUntilUtc = null;
        user.UpdatedAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);

        return new UserOperationResult(UserOperationStatus.Success, User: Map(user));
    }

    public async Task<UserOperationResult> DeactivateAsync(Guid id, CancellationToken ct)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == id, ct);
        if (user is null)
        {
            return new UserOperationResult(UserOperationStatus.NotFound, "user_not_found");
        }

        if (!user.IsActive)
        {
            return new UserOperationResult(UserOperationStatus.Success, User: Map(user));
        }

        if (user.Role == UserRole.Admin)
        {
            var otherActiveAdmins = await _db.Users.CountAsync(
                u => u.Role == UserRole.Admin && u.IsActive && u.Id != id,
                ct);
            if (otherActiveAdmins == 0)
            {
                return new UserOperationResult(
                    UserOperationStatus.Forbidden,
                    "last_admin_protected",
                    "Cannot deactivate the last active administrator.");
            }
        }

        user.IsActive = false;
        user.UpdatedAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);

        return new UserOperationResult(UserOperationStatus.Success, User: Map(user));
    }

    private static UserResponse Map(User user) => new()
    {
        Id = user.Id,
        Username = user.Username,
        Role = user.Role,
        IsActive = user.IsActive,
        FailedLoginCount = user.FailedLoginCount,
        LockedUntilUtc = user.LockedUntilUtc,
        LastLoginUtc = user.LastLoginUtc,
        CreatedAtUtc = user.CreatedAtUtc,
        UpdatedAtUtc = user.UpdatedAtUtc
    };
}
