using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using CartPulse.Api.Security;
using CartPulse.Shared.Enums;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace CartPulse.Tests.Security;

public class CurrentUserAccessorTests
{
    private static HttpContextAccessor BuildAccessor(ClaimsPrincipal? principal)
    {
        var ctx = new DefaultHttpContext();
        if (principal is not null) ctx.User = principal;
        return new HttpContextAccessor { HttpContext = ctx };
    }

    private static ClaimsPrincipal BuildPrincipal(Guid id, string username, UserRole role)
    {
        var identity = new ClaimsIdentity(new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, id.ToString()),
            new Claim(JwtRegisteredClaimNames.UniqueName, username),
            new Claim(ClaimTypes.NameIdentifier, id.ToString()),
            new Claim(ClaimTypes.Name, username),
            new Claim(ClaimTypes.Role, role.ToString())
        }, authenticationType: "test");
        return new ClaimsPrincipal(identity);
    }

    [Fact]
    public void Get_ReturnsNull_ForUnauthenticatedRequest()
    {
        var accessor = new CurrentUserAccessor(BuildAccessor(principal: null));
        Assert.Null(accessor.Get());
    }

    [Fact]
    public void Require_Throws_ForUnauthenticatedRequest()
    {
        var accessor = new CurrentUserAccessor(BuildAccessor(principal: null));
        Assert.Throws<UnauthorizedAccessException>(() => accessor.Require());
    }

    [Fact]
    public void Get_ResolvesIdAndRoleFromClaims()
    {
        var id = Guid.Parse("11111111-1111-1111-1111-111111111111");
        var principal = BuildPrincipal(id, "alice", UserRole.Admin);
        var accessor = new CurrentUserAccessor(BuildAccessor(principal));

        var current = accessor.Require();
        Assert.Equal(id, current.UserId);
        Assert.Equal("alice", current.Username);
        Assert.Equal(UserRole.Admin, current.Role);
        Assert.True(current.IsAdmin);
    }

    [Fact]
    public void Get_FallsBackToAnalyst_WhenRoleClaimMissing()
    {
        var id = Guid.Parse("22222222-2222-2222-2222-222222222222");
        var identity = new ClaimsIdentity(new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, id.ToString()),
            new Claim(JwtRegisteredClaimNames.UniqueName, "bob"),
        }, authenticationType: "test");
        var accessor = new CurrentUserAccessor(BuildAccessor(new ClaimsPrincipal(identity)));

        var current = accessor.Require();
        Assert.Equal(UserRole.Analyst, current.Role);
        Assert.False(current.IsAdmin);
    }
}
