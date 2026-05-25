using CartPulse.Api.Data;
using CartPulse.Api.Models;
using CartPulse.Api.Services.Notifications;
using CartPulse.Api.Services.Versioning;
using CartPulse.Shared.Dtos.Canary;
using CartPulse.Shared.Enums;
using Microsoft.EntityFrameworkCore;

namespace CartPulse.Api.Services.Canary;

public interface ICanaryEvaluator
{
    public const int EvaluationWindowHours = 24;
    public const int MinimumSamplesForRollback = 5;

    Task<List<CanaryEvaluationResponse>> EvaluateAllAsync(CancellationToken ct);
    Task<CanaryEvaluationResponse?> EvaluateAsync(Guid canaryConfigId, CancellationToken ct);
    Task<CanaryRollbackResponse> RollbackAsync(Guid canaryConfigId, Guid? actorId, string? note, CancellationToken ct);
}

public sealed class CanaryEvaluator : ICanaryEvaluator
{
    public const string InterventionEntityType = "Intervention";

    private readonly AppDbContext _db;
    private readonly IConfigVersionService _versions;
    private readonly INotificationService _notifications;

    public CanaryEvaluator(
        AppDbContext db,
        IConfigVersionService versions,
        INotificationService notifications)
    {
        _db = db;
        _versions = versions;
        _notifications = notifications;
    }

    public async Task<List<CanaryEvaluationResponse>> EvaluateAllAsync(CancellationToken ct)
    {
        var configs = await _db.CanaryConfigs.Where(c => c.IsActive).ToListAsync(ct);
        var results = new List<CanaryEvaluationResponse>(configs.Count);
        foreach (var config in configs)
        {
            var result = await EvaluateInternalAsync(config, ct);
            if (result is not null) results.Add(result);
        }
        return results;
    }

    public async Task<CanaryEvaluationResponse?> EvaluateAsync(Guid canaryConfigId, CancellationToken ct)
    {
        var config = await _db.CanaryConfigs.FirstOrDefaultAsync(c => c.Id == canaryConfigId, ct);
        if (config is null) return null;
        return await EvaluateInternalAsync(config, ct);
    }

    public async Task<CanaryRollbackResponse> RollbackAsync(Guid canaryConfigId, Guid? actorId, string? note, CancellationToken ct)
    {
        var config = await _db.CanaryConfigs.FirstOrDefaultAsync(c => c.Id == canaryConfigId, ct);
        if (config is null)
        {
            return new CanaryRollbackResponse
            {
                CanaryConfigId = canaryConfigId,
                Applied = false,
                Reason = "canary_not_found"
            };
        }

        return await ExecuteRollbackAsync(config, actorId, note ?? "manual_rollback", ct);
    }

    private async Task<CanaryEvaluationResponse?> EvaluateInternalAsync(CanaryConfig config, CancellationToken ct)
    {
        var response = new CanaryEvaluationResponse
        {
            CanaryConfigId = config.Id,
            EntityType = config.EntityType,
            EntityId = config.EntityId,
            Threshold = config.SuccessThreshold
        };

        if (!string.Equals(config.EntityType, InterventionEntityType, StringComparison.OrdinalIgnoreCase))
        {
            // Only intervention canary configs have a measurable success signal in this build.
            response.SuccessRate = 0m;
            return response;
        }

        if (!Guid.TryParse(config.EntityId, out var interventionId))
        {
            return response;
        }

        var sinceUtc = DateTime.UtcNow.AddHours(-ICanaryEvaluator.EvaluationWindowHours);

        // Triggers in the window for this intervention, restricted to visitors who fell into the canary cohort.
        var query =
            from t in _db.InterventionTriggers.AsNoTracking()
            join a in _db.CanaryAssignments.AsNoTracking()
                on new { CanaryConfigId = config.Id, t.VisitorId }
                equals new { a.CanaryConfigId, a.VisitorId }
            where t.InterventionId == interventionId
                  && t.TriggeredAtUtc >= sinceUtc
                  && a.InCanary
            select t.ConvertedToSuccess;

        var triggerOutcomes = await query.ToListAsync(ct);
        response.CanarySamples = triggerOutcomes.Count;
        response.Successes = triggerOutcomes.Count(x => x);
        response.SuccessRate = response.CanarySamples == 0
            ? 0m
            : Math.Round((decimal)response.Successes / response.CanarySamples, 4);

        response.BelowThreshold =
            response.CanarySamples >= ICanaryEvaluator.MinimumSamplesForRollback
            && response.SuccessRate < config.SuccessThreshold;

        if (response.BelowThreshold)
        {
            var rollback = await ExecuteRollbackAsync(
                config,
                actorId: null,
                note: $"auto_rollback: success_rate={response.SuccessRate} below threshold={config.SuccessThreshold}",
                ct);
            response.RollbackTriggered = rollback.Applied;
            response.RollbackReason = rollback.Reason;
            response.RolledBackToVersionId = rollback.RolledBackToVersionId;
            response.NotificationId = rollback.NotificationId;
        }

        return response;
    }

    private async Task<CanaryRollbackResponse> ExecuteRollbackAsync(
        CanaryConfig config,
        Guid? actorId,
        string note,
        CancellationToken ct)
    {
        var priorVersion = await _db.ConfigVersions
            .AsNoTracking()
            .Where(v => v.EntityType == config.EntityType
                        && v.EntityId == config.EntityId
                        && v.ChangedAtUtc < config.CreatedAtUtc)
            .OrderByDescending(v => v.ChangedAtUtc)
            .FirstOrDefaultAsync(ct);

        if (priorVersion is null)
        {
            return new CanaryRollbackResponse
            {
                CanaryConfigId = config.Id,
                Applied = false,
                Reason = "no_prior_version_to_revert_to"
            };
        }

        var revertOutcome = await _versions.RevertAsync(priorVersion.Id, actorId, note, ct);

        config.IsActive = false;
        config.UpdatedAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);

        var notification = await _notifications.CreateAsync(
            title: $"Canary rollback: {config.EntityType} {config.EntityId}",
            body: $"Canary {config.Id} reverted to version {priorVersion.Id} ({note}).",
            severity: AlertSeverity.Warning,
            category: "canary",
            targetUserId: null,
            ct);

        return new CanaryRollbackResponse
        {
            CanaryConfigId = config.Id,
            Applied = true,
            Reason = note,
            RolledBackToVersionId = priorVersion.Id,
            NewVersionId = revertOutcome?.NewVersionId,
            NotificationId = notification.Id
        };
    }
}

public sealed class CanaryEvaluatorBackgroundService : BackgroundService
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromMinutes(15);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<CanaryEvaluatorBackgroundService> _logger;

    public CanaryEvaluatorBackgroundService(
        IServiceScopeFactory scopeFactory,
        ILogger<CanaryEvaluatorBackgroundService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Initial delay to let migrations + seeding settle.
        try
        {
            await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
        }
        catch (TaskCanceledException) { return; }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = _scopeFactory.CreateAsyncScope();
                var evaluator = scope.ServiceProvider.GetRequiredService<ICanaryEvaluator>();
                await evaluator.EvaluateAllAsync(stoppingToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Canary evaluation cycle failed.");
            }

            try
            {
                await Task.Delay(PollInterval, stoppingToken);
            }
            catch (TaskCanceledException)
            {
                break;
            }
        }
    }
}
