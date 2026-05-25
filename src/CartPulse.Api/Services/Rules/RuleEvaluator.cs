using CartPulse.Api.Data;
using CartPulse.Api.Models;
using CartPulse.Shared.Dtos.Rules;
using Microsoft.EntityFrameworkCore;

namespace CartPulse.Api.Services.Rules;

public interface IRuleEvaluator
{
    Task<RuleEvaluationResponse> EvaluateAsync(IReadOnlyCollection<Guid>? sessionIds, CancellationToken ct);
    Task<RuleEvaluationResponse> EvaluateAllAsync(CancellationToken ct);
}

public sealed class RuleEvaluator : IRuleEvaluator
{
    private readonly AppDbContext _db;
    private readonly IAbandonmentRateCalculator _rateCalculator;

    public RuleEvaluator(AppDbContext db, IAbandonmentRateCalculator rateCalculator)
    {
        _db = db;
        _rateCalculator = rateCalculator;
    }

    public Task<RuleEvaluationResponse> EvaluateAllAsync(CancellationToken ct)
        => EvaluateAsync(sessionIds: null, ct);

    public async Task<RuleEvaluationResponse> EvaluateAsync(IReadOnlyCollection<Guid>? sessionIds, CancellationToken ct)
    {
        var response = new RuleEvaluationResponse();

        var rules = await _db.AbandonmentRules
            .AsNoTracking()
            .Where(r => r.Active)
            .ToListAsync(ct);
        response.RulesEvaluated = rules.Count;

        var sessionsQuery = _db.Sessions
            .Include(s => s.PageViews)
            .AsQueryable();
        if (sessionIds is not null && sessionIds.Count > 0)
        {
            sessionsQuery = sessionsQuery.Where(s => sessionIds.Contains(s.Id));
        }

        var sessions = await sessionsQuery.ToListAsync(ct);
        response.SessionsEvaluated = sessions.Count;

        if (sessions.Count == 0)
        {
            return response;
        }

        var scopeIds = sessions.Select(s => s.Id).ToList();
        var existingTags = await _db.SessionAbandonmentTags
            .Where(t => scopeIds.Contains(t.SessionId))
            .ToListAsync(ct);

        if (existingTags.Count > 0)
        {
            _db.SessionAbandonmentTags.RemoveRange(existingTags);
            response.TagsRemoved = existingTags.Count;
        }

        if (rules.Count > 0)
        {
            foreach (var session in sessions)
            {
                foreach (var rule in rules)
                {
                    if (Matches(rule, session))
                    {
                        _db.SessionAbandonmentTags.Add(new SessionAbandonmentTag
                        {
                            SessionId = session.Id,
                            RuleId = rule.Id,
                            Category = rule.Category,
                            CreatedAtUtc = DateTime.UtcNow
                        });
                        response.TagsCreated++;
                    }
                }
            }
        }

        await _db.SaveChangesAsync(ct);

        response.ProductsRecalculated = await _rateCalculator.RecomputeAllAsync(ct);
        return response;
    }

    internal static bool Matches(AbandonmentRule rule, Session session)
    {
        var hasCart = rule.CartValueThreshold.HasValue;
        var hasIdle = rule.IdleSecondsThreshold.HasValue;

        if (!hasCart && !hasIdle)
        {
            return false;
        }

        bool cartMatched = !hasCart || session.CartValueUsd > rule.CartValueThreshold!.Value;
        bool idleMatched = !hasIdle || IdleMatches(rule, session);

        if (rule.Operator?.Equals("OR", StringComparison.OrdinalIgnoreCase) == true)
        {
            // For OR, only the configured conditions count.
            if (hasCart && cartMatched) return true;
            if (hasIdle && idleMatched) return true;
            return false;
        }

        // Default AND semantics across configured conditions.
        if (hasCart && !cartMatched) return false;
        if (hasIdle && !idleMatched) return false;
        return true;
    }

    private static bool IdleMatches(AbandonmentRule rule, Session session)
    {
        var threshold = rule.IdleSecondsThreshold!.Value;
        var scope = rule.PageScope;

        if (string.IsNullOrWhiteSpace(scope))
        {
            return session.PageViews.Any(pv => pv.DwellSeconds > threshold);
        }

        return session.PageViews.Any(pv =>
            pv.DwellSeconds > threshold &&
            PageMatchesScope(pv.PageUrl, scope));
    }

    private static bool PageMatchesScope(string? pageUrl, string scope)
    {
        if (string.IsNullOrWhiteSpace(pageUrl)) return false;
        var normalized = pageUrl.Trim();
        if (normalized.StartsWith("/", StringComparison.Ordinal))
        {
            normalized = normalized.Substring(1);
        }
        var firstSegment = normalized.Split(new[] { '/', '?', '#' }, 2, StringSplitOptions.RemoveEmptyEntries)
            .FirstOrDefault() ?? string.Empty;
        return string.Equals(firstSegment, scope, StringComparison.OrdinalIgnoreCase)
               || normalized.StartsWith(scope, StringComparison.OrdinalIgnoreCase);
    }
}
