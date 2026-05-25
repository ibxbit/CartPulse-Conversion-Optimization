using System;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Bunit;
using CartPulse.Client.Auth;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using Xunit;

namespace CartPulse.Tests.Components;

/// <summary>
/// Tests for the frontend's authentication state provider. The provider is
/// the gate the rest of the SPA uses to decide whether a user is signed in
/// and what role they have — so role/expiry/parsing bugs would silently
/// expand the privileges of every authenticated screen.
/// </summary>
public class JwtAuthenticationStateProviderTests
{
    private static string BuildJwt(string username, string role, DateTime? expUtc = null)
    {
        var header = "{\"alg\":\"none\",\"typ\":\"JWT\"}";
        var exp = expUtc ?? DateTime.UtcNow.AddMinutes(30);
        var payload = new
        {
            sub = Guid.NewGuid().ToString(),
            unique_name = username,
            role = role,
            jti = Guid.NewGuid().ToString(),
            exp = new DateTimeOffset(exp, TimeSpan.Zero).ToUnixTimeSeconds(),
        };
        return Encode(header) + "." + Encode(JsonSerializer.Serialize(payload)) + ".signature";

        static string Encode(string text)
            => Convert.ToBase64String(Encoding.UTF8.GetBytes(text))
                .TrimEnd('=')
                .Replace('+', '-')
                .Replace('/', '_');
    }

    private static JwtAuthenticationStateProvider NewProvider(TestContext ctx)
    {
        // Loose mode lets the provider's localStorage calls succeed without
        // explicit per-call setup — we only care about the in-memory state here.
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        var js = ctx.Services.GetRequiredService<IJSRuntime>();
        return new JwtAuthenticationStateProvider(js);
    }

    [Fact]
    public async Task GetAuthenticationStateAsync_NoToken_ReturnsAnonymous()
    {
        using var ctx = new TestContext();
        var provider = NewProvider(ctx);

        var state = await provider.GetAuthenticationStateAsync();

        Assert.False(state.User.Identity?.IsAuthenticated);
    }

    [Fact]
    public async Task SignInAsync_ValidToken_PopulatesNameAndRoleClaims()
    {
        using var ctx = new TestContext();
        var provider = NewProvider(ctx);

        var jwt = BuildJwt("alice", "Analyst");
        await provider.SignInAsync(jwt);

        var state = await provider.GetAuthenticationStateAsync();
        Assert.True(state.User.Identity?.IsAuthenticated);
        Assert.Equal("alice", state.User.FindFirst(ClaimTypes.Name)?.Value);
        Assert.Equal("Analyst", state.User.FindFirst(ClaimTypes.Role)?.Value);
    }

    [Fact]
    public async Task SignInAsync_ExpiredToken_RemainsAnonymous()
    {
        using var ctx = new TestContext();
        var provider = NewProvider(ctx);

        var expiredJwt = BuildJwt("bob", "Admin", expUtc: DateTime.UtcNow.AddMinutes(-5));
        await provider.SignInAsync(expiredJwt);

        var state = await provider.GetAuthenticationStateAsync();
        Assert.False(state.User.Identity?.IsAuthenticated);
    }

    [Fact]
    public async Task SignInAsync_MalformedToken_TreatedAsAnonymous()
    {
        using var ctx = new TestContext();
        var provider = NewProvider(ctx);

        await provider.SignInAsync("not.a.realjwt.atall");

        var state = await provider.GetAuthenticationStateAsync();
        Assert.False(state.User.Identity?.IsAuthenticated);
    }

    [Fact]
    public async Task SignOutAsync_ClearsAuthenticatedState()
    {
        using var ctx = new TestContext();
        var provider = NewProvider(ctx);

        await provider.SignInAsync(BuildJwt("carol", "Admin"));
        var afterSignIn = await provider.GetAuthenticationStateAsync();
        Assert.True(afterSignIn.User.Identity?.IsAuthenticated);

        await provider.SignOutAsync();
        var afterSignOut = await provider.GetAuthenticationStateAsync();
        Assert.False(afterSignOut.User.Identity?.IsAuthenticated);
    }

    [Fact]
    public async Task SignInAsync_NullOrEmpty_Throws()
    {
        using var ctx = new TestContext();
        var provider = NewProvider(ctx);

        await Assert.ThrowsAsync<ArgumentException>(() => provider.SignInAsync(string.Empty));
    }
}
