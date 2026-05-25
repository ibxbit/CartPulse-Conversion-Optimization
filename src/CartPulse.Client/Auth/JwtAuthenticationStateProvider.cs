using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.JSInterop;

namespace CartPulse.Client.Auth;

public sealed class JwtAuthenticationStateProvider : AuthenticationStateProvider
{
    public const string TokenStorageKey = "cartpulse.jwt";

    private static readonly AuthenticationState Anonymous =
        new(new ClaimsPrincipal(new ClaimsIdentity()));

    private readonly IJSRuntime _js;
    private string? _cachedToken;
    private bool _initialized;

    public JwtAuthenticationStateProvider(IJSRuntime js)
    {
        _js = js;
    }

    public async Task<string?> GetTokenAsync()
    {
        if (!_initialized)
        {
            try
            {
                _cachedToken = await _js.InvokeAsync<string?>("localStorage.getItem", TokenStorageKey);
            }
            catch
            {
                _cachedToken = null;
            }
            _initialized = true;
        }
        return _cachedToken;
    }

    public async Task SignInAsync(string token)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            throw new ArgumentException("Token must be non-empty.", nameof(token));
        }
        _cachedToken = token;
        _initialized = true;
        await _js.InvokeVoidAsync("localStorage.setItem", TokenStorageKey, token);
        NotifyAuthenticationStateChanged(Task.FromResult(BuildState(token)));
    }

    public async Task SignOutAsync()
    {
        _cachedToken = null;
        _initialized = true;
        try
        {
            await _js.InvokeVoidAsync("localStorage.removeItem", TokenStorageKey);
        }
        catch
        {
            // ignore JS errors during logout
        }
        NotifyAuthenticationStateChanged(Task.FromResult(Anonymous));
    }

    public override async Task<AuthenticationState> GetAuthenticationStateAsync()
    {
        var token = await GetTokenAsync();
        if (string.IsNullOrWhiteSpace(token)) return Anonymous;
        return BuildState(token);
    }

    private static AuthenticationState BuildState(string jwt)
    {
        var claims = ParseClaimsFromJwt(jwt);
        if (claims is null || claims.Count == 0) return Anonymous;

        if (TryGetExpUnix(claims, out var expUnix))
        {
            var expiresUtc = DateTimeOffset.FromUnixTimeSeconds(expUnix).UtcDateTime;
            if (expiresUtc <= DateTime.UtcNow) return Anonymous;
        }

        var identity = new ClaimsIdentity(claims, authenticationType: "jwt", nameType: ClaimTypes.Name, roleType: ClaimTypes.Role);
        return new AuthenticationState(new ClaimsPrincipal(identity));
    }

    private static List<Claim>? ParseClaimsFromJwt(string jwt)
    {
        var parts = jwt.Split('.');
        if (parts.Length < 2) return null;
        var payload = parts[1];
        var jsonBytes = DecodeBase64Url(payload);
        if (jsonBytes is null) return null;

        Dictionary<string, JsonElement>? values;
        try
        {
            values = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(jsonBytes);
        }
        catch (JsonException)
        {
            return null;
        }
        if (values is null) return null;

        var claims = new List<Claim>(values.Count);
        foreach (var (key, element) in values)
        {
            switch (element.ValueKind)
            {
                case JsonValueKind.String:
                    claims.Add(MapClaim(key, element.GetString() ?? string.Empty));
                    break;
                case JsonValueKind.Number:
                    claims.Add(MapClaim(key, element.GetRawText()));
                    break;
                case JsonValueKind.True:
                case JsonValueKind.False:
                    claims.Add(MapClaim(key, element.GetBoolean().ToString()));
                    break;
                case JsonValueKind.Array:
                    foreach (var entry in element.EnumerateArray())
                    {
                        claims.Add(MapClaim(key, entry.ToString() ?? string.Empty));
                    }
                    break;
                default:
                    claims.Add(MapClaim(key, element.GetRawText()));
                    break;
            }
        }
        return claims;
    }

    private static Claim MapClaim(string key, string value)
    {
        return key switch
        {
            "sub" => new Claim(ClaimTypes.NameIdentifier, value),
            "unique_name" => new Claim(ClaimTypes.Name, value),
            "role" => new Claim(ClaimTypes.Role, value),
            _ => new Claim(key, value)
        };
    }

    private static bool TryGetExpUnix(List<Claim> claims, out long expUnix)
    {
        expUnix = 0;
        foreach (var c in claims)
        {
            if (c.Type == "exp" && long.TryParse(c.Value, out var v))
            {
                expUnix = v;
                return true;
            }
        }
        return false;
    }

    private static byte[]? DecodeBase64Url(string input)
    {
        var sb = new StringBuilder(input);
        sb.Replace('-', '+').Replace('_', '/');
        var pad = sb.Length % 4;
        if (pad == 2) sb.Append("==");
        else if (pad == 3) sb.Append("=");
        else if (pad != 0) return null;
        try
        {
            return Convert.FromBase64String(sb.ToString());
        }
        catch (FormatException)
        {
            return null;
        }
    }
}
