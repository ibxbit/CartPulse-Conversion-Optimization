using CartPulse.Api.Data;
using CartPulse.Api.Models;
using CartPulse.Shared.Dtos.Rules;
using CartPulse.Shared.Enums;
using Microsoft.EntityFrameworkCore;

namespace CartPulse.Api.Services.Rules;

public enum RuleOperationStatus
{
    Success = 0,
    NotFound = 1,
    Conflict = 2,
    Validation = 3
}

public sealed record RuleOperationResult(
    RuleOperationStatus Status,
    string? ErrorCode = null,
    string? Message = null,
    RuleResponse? Rule = null);

public interface IAbandonmentRuleService
{
    public const int MaxActiveRules = 30;

    Task<List<RuleResponse>> ListAsync(AbandonmentCategory? category, bool? activeOnly, CancellationToken ct);
    Task<RuleResponse?> GetAsync(Guid id, CancellationToken ct);
    Task<RuleOperationResult> CreateAsync(CreateRuleRequest request, CancellationToken ct);
    Task<RuleOperationResult> UpdateAsync(Guid id, UpdateRuleRequest request, CancellationToken ct);
    Task<RuleOperationResult> DeleteAsync(Guid id, CancellationToken ct);
    Task<int> BulkDeleteAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct);
}

public sealed class AbandonmentRuleService : IAbandonmentRuleService
{
    private static readonly HashSet<string> AllowedOperators = new(StringComparer.OrdinalIgnoreCase) { "AND", "OR" };
    private static readonly HashSet<AbandonmentCategory> AllowedCategories = new(Enum.GetValues<AbandonmentCategory>());

    private readonly AppDbContext _db;

    public AbandonmentRuleService(AppDbContext db)
    {
        _db = db;
    }

    public async Task<List<RuleResponse>> ListAsync(AbandonmentCategory? category, bool? activeOnly, CancellationToken ct)
    {
        var query = _db.AbandonmentRules.AsNoTracking();
        if (category.HasValue)
        {
            query = query.Where(r => r.Category == category.Value);
        }
        if (activeOnly == true)
        {
            query = query.Where(r => r.Active);
        }
        return await query
            .OrderBy(r => r.Category)
            .ThenBy(r => r.Name)
            .Select(r => Map(r))
            .ToListAsync(ct);
    }

    public async Task<RuleResponse?> GetAsync(Guid id, CancellationToken ct)
    {
        var rule = await _db.AbandonmentRules.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, ct);
        return rule is null ? null : Map(rule);
    }

    public async Task<RuleOperationResult> CreateAsync(CreateRuleRequest request, CancellationToken ct)
    {
        var validation = Validate(request.Category, request.Operator,
            request.CartValueThreshold, request.IdleSecondsThreshold);
        if (validation is not null)
        {
            return validation;
        }

        if (request.Active)
        {
            var activeCount = await _db.AbandonmentRules.CountAsync(r => r.Active, ct);
            if (activeCount >= IAbandonmentRuleService.MaxActiveRules)
            {
                return new RuleOperationResult(
                    RuleOperationStatus.Conflict,
                    "rule_cap_reached",
                    $"Maximum of {IAbandonmentRuleService.MaxActiveRules} active abandonment rules reached.");
            }
        }

        var nowUtc = DateTime.UtcNow;
        var rule = new AbandonmentRule
        {
            Name = request.Name.Trim(),
            Category = request.Category,
            CartValueThreshold = request.CartValueThreshold,
            IdleSecondsThreshold = request.IdleSecondsThreshold,
            PageScope = NormalizeScope(request.PageScope),
            Operator = request.Operator.ToUpperInvariant(),
            Active = request.Active,
            CreatedAtUtc = nowUtc,
            UpdatedAtUtc = nowUtc
        };

        _db.AbandonmentRules.Add(rule);
        await _db.SaveChangesAsync(ct);

        return new RuleOperationResult(RuleOperationStatus.Success, Rule: Map(rule));
    }

    public async Task<RuleOperationResult> UpdateAsync(Guid id, UpdateRuleRequest request, CancellationToken ct)
    {
        var validation = Validate(request.Category, request.Operator,
            request.CartValueThreshold, request.IdleSecondsThreshold);
        if (validation is not null)
        {
            return validation;
        }

        var rule = await _db.AbandonmentRules.FirstOrDefaultAsync(r => r.Id == id, ct);
        if (rule is null)
        {
            return new RuleOperationResult(RuleOperationStatus.NotFound, "rule_not_found");
        }

        var willBeActive = request.Active;
        if (willBeActive && !rule.Active)
        {
            var activeCount = await _db.AbandonmentRules.CountAsync(r => r.Active && r.Id != id, ct);
            if (activeCount >= IAbandonmentRuleService.MaxActiveRules)
            {
                return new RuleOperationResult(
                    RuleOperationStatus.Conflict,
                    "rule_cap_reached",
                    $"Maximum of {IAbandonmentRuleService.MaxActiveRules} active abandonment rules reached.");
            }
        }

        rule.Name = request.Name.Trim();
        rule.Category = request.Category;
        rule.CartValueThreshold = request.CartValueThreshold;
        rule.IdleSecondsThreshold = request.IdleSecondsThreshold;
        rule.PageScope = NormalizeScope(request.PageScope);
        rule.Operator = request.Operator.ToUpperInvariant();
        rule.Active = request.Active;
        rule.UpdatedAtUtc = DateTime.UtcNow;

        await _db.SaveChangesAsync(ct);
        return new RuleOperationResult(RuleOperationStatus.Success, Rule: Map(rule));
    }

    public async Task<RuleOperationResult> DeleteAsync(Guid id, CancellationToken ct)
    {
        var rule = await _db.AbandonmentRules.FirstOrDefaultAsync(r => r.Id == id, ct);
        if (rule is null)
        {
            return new RuleOperationResult(RuleOperationStatus.NotFound, "rule_not_found");
        }
        _db.AbandonmentRules.Remove(rule);
        await _db.SaveChangesAsync(ct);
        return new RuleOperationResult(RuleOperationStatus.Success);
    }

    public async Task<int> BulkDeleteAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        if (ids.Count == 0) return 0;
        var rules = await _db.AbandonmentRules.Where(r => ids.Contains(r.Id)).ToListAsync(ct);
        _db.AbandonmentRules.RemoveRange(rules);
        await _db.SaveChangesAsync(ct);
        return rules.Count;
    }

    private RuleOperationResult? Validate(
        AbandonmentCategory category,
        string op,
        decimal? cartValueThreshold,
        int? idleSecondsThreshold)
    {
        if (!AllowedCategories.Contains(category))
        {
            return new RuleOperationResult(
                RuleOperationStatus.Validation,
                "invalid_category",
                "Category must be one of the five abandonment categories.");
        }
        if (string.IsNullOrWhiteSpace(op) || !AllowedOperators.Contains(op))
        {
            return new RuleOperationResult(
                RuleOperationStatus.Validation,
                "invalid_operator",
                "Operator must be 'AND' or 'OR'.");
        }
        if (cartValueThreshold is null && idleSecondsThreshold is null)
        {
            return new RuleOperationResult(
                RuleOperationStatus.Validation,
                "missing_threshold",
                "At least one of CartValueThreshold or IdleSecondsThreshold is required.");
        }
        return null;
    }

    private static string? NormalizeScope(string? scope)
    {
        if (string.IsNullOrWhiteSpace(scope)) return null;
        var s = scope.Trim();
        return s.StartsWith("/", StringComparison.Ordinal) ? s.Substring(1) : s;
    }

    internal static RuleResponse Map(AbandonmentRule rule) => new()
    {
        Id = rule.Id,
        Name = rule.Name,
        Category = rule.Category,
        CartValueThreshold = rule.CartValueThreshold,
        IdleSecondsThreshold = rule.IdleSecondsThreshold,
        PageScope = rule.PageScope,
        Operator = rule.Operator,
        Active = rule.Active,
        CreatedAtUtc = rule.CreatedAtUtc,
        UpdatedAtUtc = rule.UpdatedAtUtc
    };
}
