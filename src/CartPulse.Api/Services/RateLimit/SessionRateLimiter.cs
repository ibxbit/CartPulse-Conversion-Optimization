using System.Collections.Concurrent;
using CartPulse.Api.Data;
using CartPulse.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace CartPulse.Api.Services.RateLimit;

public sealed class RateLimitDecision
{
    public bool Allowed { get; init; }
    public int Limit { get; init; }
    public int Used { get; init; }
    public TimeSpan? RetryAfter { get; init; }
}

public interface ISessionRateLimiter
{
    int RequestsPerWindow { get; }
    TimeSpan Window { get; }
    RateLimitDecision Check(string sessionKey, DateTime nowUtc);
}

public sealed class SessionRateLimiter : ISessionRateLimiter
{
    private readonly int _cap;
    private readonly TimeSpan _window;
    private readonly IServiceScopeFactory _scopeFactory;

    private readonly ConcurrentDictionary<string, Bucket> _buckets = new();

    public int RequestsPerWindow => _cap;
    public TimeSpan Window => _window;

    public SessionRateLimiter(IConfiguration configuration, IServiceScopeFactory scopeFactory)
    {
        _scopeFactory = scopeFactory;

        _cap = configuration.GetValue<int?>("RateLimit:RequestsPerMinute") ?? 120;
        var windowSeconds = configuration.GetValue<int?>("RateLimit:WindowSeconds") ?? 60;

        if (_cap <= 0)
        {
            throw new InvalidOperationException("RateLimit:RequestsPerMinute must be > 0.");
        }
        if (windowSeconds <= 0)
        {
            throw new InvalidOperationException("RateLimit:WindowSeconds must be > 0.");
        }

        _window = TimeSpan.FromSeconds(windowSeconds);
    }

    public RateLimitDecision Check(string sessionKey, DateTime nowUtc)
    {
        if (string.IsNullOrEmpty(sessionKey))
        {
            throw new ArgumentException("Session key is required.", nameof(sessionKey));
        }

        var bucket = _buckets.GetOrAdd(sessionKey, _ => new Bucket());

        bool allowed;
        int used;
        DateTime? oldestRetained;

        lock (bucket.SyncRoot)
        {
            var threshold = nowUtc - _window;
            while (bucket.Timestamps.Count > 0 && bucket.Timestamps.Peek() <= threshold)
            {
                bucket.Timestamps.Dequeue();
            }

            if (bucket.Timestamps.Count >= _cap)
            {
                allowed = false;
                used = bucket.Timestamps.Count;
                oldestRetained = bucket.Timestamps.Count > 0 ? bucket.Timestamps.Peek() : null;
            }
            else
            {
                bucket.Timestamps.Enqueue(nowUtc);
                allowed = true;
                used = bucket.Timestamps.Count;
                oldestRetained = bucket.Timestamps.Peek();
            }
        }

        if (allowed)
        {
            _ = FlushAsync(sessionKey, nowUtc, used);
            return new RateLimitDecision
            {
                Allowed = true,
                Limit = _cap,
                Used = used,
                RetryAfter = null
            };
        }

        TimeSpan retry;
        if (oldestRetained.HasValue)
        {
            retry = (oldestRetained.Value + _window) - nowUtc;
            if (retry <= TimeSpan.Zero)
            {
                retry = TimeSpan.FromSeconds(1);
            }
        }
        else
        {
            retry = _window;
        }

        return new RateLimitDecision
        {
            Allowed = false,
            Limit = _cap,
            Used = used,
            RetryAfter = retry
        };
    }

    private async Task FlushAsync(string sessionKey, DateTime nowUtc, int count)
    {
        try
        {
            var windowStart = new DateTime(
                nowUtc.Year,
                nowUtc.Month,
                nowUtc.Day,
                nowUtc.Hour,
                nowUtc.Minute,
                0,
                DateTimeKind.Utc);

            await using var scope = _scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            var existing = await db.RateLimitCounters
                .FirstOrDefaultAsync(r => r.SessionKey == sessionKey && r.WindowStartUtc == windowStart);

            if (existing is null)
            {
                db.RateLimitCounters.Add(new RateLimitCounter
                {
                    SessionKey = sessionKey,
                    WindowStartUtc = windowStart,
                    RequestCount = count,
                    UpdatedAtUtc = nowUtc
                });
            }
            else
            {
                if (count > existing.RequestCount)
                {
                    existing.RequestCount = count;
                }
                existing.UpdatedAtUtc = nowUtc;
            }

            await db.SaveChangesAsync();
        }
        catch
        {
            // Best-effort persistence; in-memory state remains authoritative for the live decision.
        }
    }

    private sealed class Bucket
    {
        public Queue<DateTime> Timestamps { get; } = new();
        public object SyncRoot { get; } = new();
    }
}
