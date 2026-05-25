using CartPulse.Api.Data;
using CartPulse.Api.Services.Audit;
using CartPulse.Api.Services.Dashboard;
using CartPulse.Shared.Enums;
using Microsoft.EntityFrameworkCore;

namespace CartPulse.Api.Services.Notifications;

public sealed record AlertScanResult(int AbandonmentSpikeAlerts, int InterventionTriggerSpikeAlerts);

public interface IAlertScanner
{
    public const decimal AbandonmentSpikeThreshold = 0.40m;
    public const int AbandonmentSpikeMinSamples = 5;
    public const int InterventionTriggerSpikeThreshold = 50;
    public const string AbandonmentSpikeCategory = "abandonment_spike";
    public const string InterventionTriggerSpikeCategory = "intervention_trigger_spike";

    Task<AlertScanResult> ScanAsync(CancellationToken ct);
}

public sealed class AlertScanner : IAlertScanner
{
    private readonly AppDbContext _db;
    private readonly INotificationService _notifications;
    private readonly IAuditLogger _audit;
    private readonly IRecentAbandonmentMetric _metric;

    public AlertScanner(
        AppDbContext db,
        INotificationService notifications,
        IAuditLogger audit,
        IRecentAbandonmentMetric metric)
    {
        _db = db;
        _notifications = notifications;
        _audit = audit;
        _metric = metric;
    }

    public async Task<AlertScanResult> ScanAsync(CancellationToken ct)
    {
        var spikeAlerts = await CheckAbandonmentSpikeAsync(ct);
        var triggerAlerts = await CheckInterventionTriggerSpikeAsync(ct);
        return new AlertScanResult(spikeAlerts, triggerAlerts);
    }

    private async Task<int> CheckAbandonmentSpikeAsync(CancellationToken ct)
    {
        var nowUtc = DateTime.UtcNow;
        var oneHourAgo = nowUtc.AddHours(-1);

        // De-dupe: skip if a recent spike alert already exists.
        var lastSpike = await _db.Notifications
            .Where(n => n.Category == IAlertScanner.AbandonmentSpikeCategory)
            .OrderByDescending(n => n.CreatedAtUtc)
            .Select(n => (DateTime?)n.CreatedAtUtc)
            .FirstOrDefaultAsync(ct);
        if (lastSpike.HasValue && lastSpike.Value > oneHourAgo)
        {
            return 0;
        }

        // Use the same metric service the dashboard reads from, so a "spike:
        // 80%" notification and the dashboard's recent-abandonment KPI cannot
        // diverge in how they count.
        var snapshot = await _metric.ComputeAsync(
            IRecentAbandonmentMetric.DefaultWindowMinutes, ct);

        if (snapshot.Samples < IAlertScanner.AbandonmentSpikeMinSamples)
        {
            return 0;
        }
        if (snapshot.Rate < IAlertScanner.AbandonmentSpikeThreshold)
        {
            return 0;
        }

        var notification = await _notifications.CreateAsync(
            title: $"Cart abandonment spike: {snapshot.RatePercent}% in last hour",
            body: $"{snapshot.Abandoned} of {snapshot.Samples} sessions in the last 60 minutes did not reach checkout-complete.",
            severity: AlertSeverity.Warning,
            category: IAlertScanner.AbandonmentSpikeCategory,
            targetUserId: null,
            ct);

        await _audit.LogAsync(
            "AlertScanner.AbandonmentSpike",
            "Notification",
            notification.Id.ToString(),
            AuditOutcome.Success,
            $"rate={snapshot.Rate:F4} samples={snapshot.Samples}",
            ct);

        return 1;
    }

    private async Task<int> CheckInterventionTriggerSpikeAsync(CancellationToken ct)
    {
        var nowUtc = DateTime.UtcNow;
        var oneDayAgo = nowUtc.AddDays(-1);

        var triggersByIntervention = await _db.InterventionTriggers
            .AsNoTracking()
            .Where(t => t.TriggeredAtUtc >= oneDayAgo)
            .GroupBy(t => t.InterventionId)
            .Select(g => new { InterventionId = g.Key, Count = g.Count() })
            .Where(x => x.Count > IAlertScanner.InterventionTriggerSpikeThreshold)
            .ToListAsync(ct);

        if (triggersByIntervention.Count == 0) return 0;

        var emitted = 0;
        foreach (var entry in triggersByIntervention)
        {
            // De-dupe per (intervention, day).
            var dedupeMarker = $"intervention={entry.InterventionId:N}";
            var alreadyAlerted = await _db.Notifications
                .AnyAsync(n => n.Category == IAlertScanner.InterventionTriggerSpikeCategory
                               && n.CreatedAtUtc >= oneDayAgo
                               && n.Body.Contains(dedupeMarker), ct);
            if (alreadyAlerted) continue;

            var intervention = await _db.Interventions
                .AsNoTracking()
                .Where(i => i.Id == entry.InterventionId)
                .Select(i => new { i.Name })
                .FirstOrDefaultAsync(ct);

            var name = intervention?.Name ?? entry.InterventionId.ToString();

            var notification = await _notifications.CreateAsync(
                title: $"Intervention '{name}' exceeded {IAlertScanner.InterventionTriggerSpikeThreshold} triggers today",
                body: $"{name} triggered {entry.Count} times in the last 24 hours ({dedupeMarker}).",
                severity: AlertSeverity.Warning,
                category: IAlertScanner.InterventionTriggerSpikeCategory,
                targetUserId: null,
                ct);

            await _audit.LogAsync(
                "AlertScanner.InterventionTriggerSpike",
                "Notification",
                notification.Id.ToString(),
                AuditOutcome.Success,
                $"interventionId={entry.InterventionId} count={entry.Count}",
                ct);

            emitted++;
        }
        return emitted;
    }
}

public sealed class AlertScannerBackgroundService : BackgroundService
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromMinutes(10);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<AlertScannerBackgroundService> _logger;

    public AlertScannerBackgroundService(
        IServiceScopeFactory scopeFactory,
        ILogger<AlertScannerBackgroundService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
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
                var scanner = scope.ServiceProvider.GetRequiredService<IAlertScanner>();
                await scanner.ScanAsync(stoppingToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Alert scan cycle failed.");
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
