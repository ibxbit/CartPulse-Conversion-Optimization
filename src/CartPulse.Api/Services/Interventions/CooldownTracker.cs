using CartPulse.Api.Data;
using CartPulse.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace CartPulse.Api.Services.Interventions;

public sealed record CooldownStatus(bool InCooldown, DateTime? CooldownUntilUtc);

public interface ICooldownTracker
{
    Task<CooldownStatus> CheckAsync(Guid interventionId, int cooldownHours, string visitorId, CancellationToken ct);
    Task<InterventionTrigger> RecordTriggerAsync(Guid interventionId, Guid? variantId, string visitorId, CancellationToken ct);
}

public sealed class CooldownTracker : ICooldownTracker
{
    private readonly AppDbContext _db;

    public CooldownTracker(AppDbContext db)
    {
        _db = db;
    }

    public async Task<CooldownStatus> CheckAsync(
        Guid interventionId,
        int cooldownHours,
        string visitorId,
        CancellationToken ct)
    {
        if (cooldownHours <= 0 || string.IsNullOrWhiteSpace(visitorId))
        {
            return new CooldownStatus(false, null);
        }

        var nowUtc = DateTime.UtcNow;
        var thresholdUtc = nowUtc.AddHours(-cooldownHours);

        var lastTrigger = await _db.InterventionTriggers
            .AsNoTracking()
            .Where(t => t.InterventionId == interventionId
                        && t.VisitorId == visitorId
                        && t.TriggeredAtUtc > thresholdUtc)
            .OrderByDescending(t => t.TriggeredAtUtc)
            .Select(t => (DateTime?)t.TriggeredAtUtc)
            .FirstOrDefaultAsync(ct);

        if (!lastTrigger.HasValue)
        {
            return new CooldownStatus(false, null);
        }

        var until = lastTrigger.Value.AddHours(cooldownHours);
        return new CooldownStatus(until > nowUtc, until);
    }

    public async Task<InterventionTrigger> RecordTriggerAsync(
        Guid interventionId,
        Guid? variantId,
        string visitorId,
        CancellationToken ct)
    {
        var trigger = new InterventionTrigger
        {
            InterventionId = interventionId,
            VariantId = variantId,
            VisitorId = visitorId,
            TriggeredAtUtc = DateTime.UtcNow
        };
        _db.InterventionTriggers.Add(trigger);
        await _db.SaveChangesAsync(ct);
        return trigger;
    }
}
