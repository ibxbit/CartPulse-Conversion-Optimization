using CartPulse.Api.Services.Users;
using CartPulse.Shared.Dtos.Users;
using CartPulse.Shared.Enums;
using CartPulse.Tests.TestHelpers;
using Xunit;

namespace CartPulse.Tests.Services.Users;

public class UserServiceTests
{
    [Fact]
    public async Task Create_RejectsDuplicateUsername()
    {
        using var f = new DbFactory();
        await using var ctx = f.CreateContext();
        var svc = new UserService(ctx, f.PasswordHasher, TestConfig.Build());

        var req = new CreateUserRequest { Username = "alice", Password = "PassPhrase#1!", Role = UserRole.Analyst };
        var first = await svc.CreateAsync(req, default);
        Assert.Equal(UserOperationStatus.Success, first.Status);
        var dup = await svc.CreateAsync(req, default);
        Assert.Equal(UserOperationStatus.Conflict, dup.Status);
        Assert.Equal("username_taken", dup.ErrorCode);
    }

    [Fact]
    public async Task Deactivate_LastAdminBlocked()
    {
        using var f = new DbFactory();
        await using var ctx = f.CreateContext();
        ctx.Users.Add(new Api.Models.User { Username = "admin", PasswordHash = "x", Role = UserRole.Admin, IsActive = true });
        await ctx.SaveChangesAsync();
        var svc = new UserService(ctx, f.PasswordHasher, TestConfig.Build());

        var admin = ctx.Users.First();
        var result = await svc.DeactivateAsync(admin.Id, default);
        Assert.Equal(UserOperationStatus.Forbidden, result.Status);
        Assert.Equal("last_admin_protected", result.ErrorCode);
    }

    [Fact]
    public async Task ResetPassword_ResetsLockout()
    {
        using var f = new DbFactory();
        await using var ctx = f.CreateContext();
        ctx.Users.Add(new Api.Models.User
        {
            Username = "u", PasswordHash = "x", Role = UserRole.Analyst, IsActive = true,
            FailedLoginCount = 4, LockedUntilUtc = DateTime.UtcNow.AddMinutes(10),
        });
        await ctx.SaveChangesAsync();
        var svc = new UserService(ctx, f.PasswordHasher, TestConfig.Build());
        var u = ctx.Users.First();

        var result = await svc.ResetPasswordAsync(u.Id, "BrandNewPass#1", default);
        Assert.Equal(UserOperationStatus.Success, result.Status);
        var refreshed = ctx.Users.First(x => x.Id == u.Id);
        Assert.Equal(0, refreshed.FailedLoginCount);
        Assert.Null(refreshed.LockedUntilUtc);
    }
}
