using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using CartPulse.Api.Services.RateLimit;

namespace CartPulse.Api.Middleware;

public sealed class RateLimitMiddleware
{
    private static readonly string[] AnonymousPathPrefixes =
    {
        "/api/auth/login",
        "/api/health",
        "/swagger"
    };

    private readonly RequestDelegate _next;
    private readonly ISessionRateLimiter _limiter;

    public RateLimitMiddleware(RequestDelegate next, ISessionRateLimiter limiter)
    {
        _next = next;
        _limiter = limiter;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        if (ShouldSkip(context))
        {
            await _next(context);
            return;
        }

        var sessionKey = ResolveSessionKey(context);
        if (sessionKey is null)
        {
            await _next(context);
            return;
        }

        var decision = _limiter.Check(sessionKey, DateTime.UtcNow);

        var remaining = Math.Max(0, decision.Limit - decision.Used);
        context.Response.Headers["X-RateLimit-Limit"] = decision.Limit.ToString(CultureInfo.InvariantCulture);
        context.Response.Headers["X-RateLimit-Remaining"] = remaining.ToString(CultureInfo.InvariantCulture);

        if (!decision.Allowed)
        {
            var retrySeconds = decision.RetryAfter.HasValue
                ? Math.Max(1, (int)Math.Ceiling(decision.RetryAfter.Value.TotalSeconds))
                : (int)Math.Ceiling(_limiter.Window.TotalSeconds);

            context.Response.StatusCode = StatusCodes.Status429TooManyRequests;
            context.Response.Headers["Retry-After"] = retrySeconds.ToString(CultureInfo.InvariantCulture);
            await context.Response.WriteAsJsonAsync(new
            {
                error = "rate_limit_exceeded",
                limit = decision.Limit,
                used = decision.Used,
                retryAfterSeconds = retrySeconds
            });
            return;
        }

        await _next(context);
    }

    private static bool ShouldSkip(HttpContext context)
    {
        var path = context.Request.Path.Value ?? string.Empty;
        foreach (var prefix in AnonymousPathPrefixes)
        {
            if (path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        return false;
    }

    private static string? ResolveSessionKey(HttpContext context)
    {
        if (context.User?.Identity?.IsAuthenticated != true)
        {
            return null;
        }
        var jti = context.User.FindFirst(JwtRegisteredClaimNames.Jti)?.Value;
        return string.IsNullOrEmpty(jti) ? null : jti;
    }
}
