using System.Collections.Concurrent;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using CartPulse.Api.Models;
using Microsoft.IdentityModel.Tokens;

namespace CartPulse.Api.Services.Auth;

public interface IJwtTokenService
{
    IssuedToken Issue(User user);
    void Revoke(string jti, DateTime expiresUtc);
    bool IsRevoked(string jti);
}

public sealed record IssuedToken(string Token, string Jti, DateTime ExpiresUtc);

public sealed class JwtTokenService : IJwtTokenService
{
    private readonly string _secret;
    private readonly string _issuer;
    private readonly string _audience;
    private readonly int _accessTokenMinutes;

    private readonly ConcurrentDictionary<string, DateTime> _revoked = new();

    public JwtTokenService(IConfiguration configuration)
    {
        _secret = configuration["Jwt:Secret"]
            ?? throw new InvalidOperationException("Jwt:Secret is not configured.");
        if (Encoding.UTF8.GetByteCount(_secret) < 32)
        {
            throw new InvalidOperationException("Jwt:Secret must be at least 32 bytes (256 bits).");
        }
        _issuer = configuration["Jwt:Issuer"] ?? "CartPulse";
        _audience = configuration["Jwt:Audience"] ?? "CartPulseClient";
        _accessTokenMinutes = configuration.GetValue<int?>("Jwt:AccessTokenMinutes") ?? 60;
    }

    public IssuedToken Issue(User user)
    {
        var jti = Guid.NewGuid().ToString("N");
        var nowUtc = DateTime.UtcNow;
        var expiresUtc = nowUtc.AddMinutes(_accessTokenMinutes);

        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new Claim(JwtRegisteredClaimNames.UniqueName, user.Username),
            new Claim(JwtRegisteredClaimNames.Jti, jti),
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new Claim(ClaimTypes.Name, user.Username),
            new Claim(ClaimTypes.Role, user.Role.ToString())
        };

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_secret));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var token = new JwtSecurityToken(
            issuer: _issuer,
            audience: _audience,
            claims: claims,
            notBefore: nowUtc,
            expires: expiresUtc,
            signingCredentials: creds);

        var encoded = new JwtSecurityTokenHandler().WriteToken(token);
        return new IssuedToken(encoded, jti, expiresUtc);
    }

    public void Revoke(string jti, DateTime expiresUtc)
    {
        _revoked[jti] = expiresUtc;
        Sweep();
    }

    public bool IsRevoked(string jti)
    {
        return _revoked.ContainsKey(jti);
    }

    private void Sweep()
    {
        var nowUtc = DateTime.UtcNow;
        foreach (var pair in _revoked)
        {
            if (pair.Value < nowUtc)
            {
                _revoked.TryRemove(pair.Key, out _);
            }
        }
    }
}
