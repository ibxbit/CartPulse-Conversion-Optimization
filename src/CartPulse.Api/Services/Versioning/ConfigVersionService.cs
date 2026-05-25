using CartPulse.Api.Data;
using CartPulse.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace CartPulse.Api.Services.Versioning;

public interface IConfigEntityReverter
{
    string EntityType { get; }
    Task ApplyAsync(string entityId, string payloadJson, CancellationToken ct);
}

public sealed record SnapshotPair(ConfigVersion Current, ConfigVersion? Previous);

public sealed record RevertOutcome(
    bool Applied,
    string? Reason,
    Guid? NewVersionId,
    Guid SourceVersionId,
    string EntityType,
    string EntityId);

public interface IConfigVersionService
{
    Task<ConfigVersion> SnapshotAsync(
        string entityType,
        string entityId,
        string payloadJson,
        Guid? userId,
        string? note = null,
        CancellationToken ct = default);

    Task<List<ConfigVersion>> ListAsync(
        string? entityType,
        string? entityId,
        int take,
        CancellationToken ct);

    Task<ConfigVersion?> GetAsync(Guid versionId, CancellationToken ct);

    Task<SnapshotPair?> GetPairAsync(Guid versionId, CancellationToken ct);

    Task<RevertOutcome?> RevertAsync(Guid versionId, Guid? actorUserId, string? note, CancellationToken ct);
}

public sealed class ConfigVersionService : IConfigVersionService
{
    private readonly AppDbContext _db;
    private readonly IReadOnlyDictionary<string, IConfigEntityReverter> _reverters;

    public ConfigVersionService(AppDbContext db, IEnumerable<IConfigEntityReverter> reverters)
    {
        _db = db;
        _reverters = reverters.ToDictionary(r => r.EntityType, StringComparer.OrdinalIgnoreCase);
    }

    public async Task<ConfigVersion> SnapshotAsync(
        string entityType,
        string entityId,
        string payloadJson,
        Guid? userId,
        string? note = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(entityType))
        {
            throw new ArgumentException("entityType is required.", nameof(entityType));
        }
        if (string.IsNullOrWhiteSpace(entityId))
        {
            throw new ArgumentException("entityId is required.", nameof(entityId));
        }
        if (payloadJson is null)
        {
            throw new ArgumentNullException(nameof(payloadJson));
        }

        var version = new ConfigVersion
        {
            EntityType = entityType,
            EntityId = entityId,
            PayloadJson = payloadJson,
            ChangedByUserId = userId,
            ChangedAtUtc = DateTime.UtcNow,
            Note = note
        };

        _db.ConfigVersions.Add(version);
        await _db.SaveChangesAsync(ct);
        return version;
    }

    public async Task<List<ConfigVersion>> ListAsync(
        string? entityType,
        string? entityId,
        int take,
        CancellationToken ct)
    {
        var query = _db.ConfigVersions.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(entityType))
        {
            query = query.Where(v => v.EntityType == entityType);
        }
        if (!string.IsNullOrWhiteSpace(entityId))
        {
            query = query.Where(v => v.EntityId == entityId);
        }

        var capped = Math.Clamp(take, 1, 500);
        return await query
            .OrderByDescending(v => v.ChangedAtUtc)
            .Take(capped)
            .ToListAsync(ct);
    }

    public Task<ConfigVersion?> GetAsync(Guid versionId, CancellationToken ct)
    {
        return _db.ConfigVersions.AsNoTracking().FirstOrDefaultAsync(v => v.Id == versionId, ct);
    }

    public async Task<SnapshotPair?> GetPairAsync(Guid versionId, CancellationToken ct)
    {
        var current = await _db.ConfigVersions
            .AsNoTracking()
            .FirstOrDefaultAsync(v => v.Id == versionId, ct);

        if (current is null)
        {
            return null;
        }

        var previous = await _db.ConfigVersions
            .AsNoTracking()
            .Where(v => v.EntityType == current.EntityType
                        && v.EntityId == current.EntityId
                        && v.ChangedAtUtc < current.ChangedAtUtc)
            .OrderByDescending(v => v.ChangedAtUtc)
            .FirstOrDefaultAsync(ct);

        return new SnapshotPair(current, previous);
    }

    public async Task<RevertOutcome?> RevertAsync(
        Guid versionId,
        Guid? actorUserId,
        string? note,
        CancellationToken ct)
    {
        var source = await _db.ConfigVersions.FirstOrDefaultAsync(v => v.Id == versionId, ct);
        if (source is null)
        {
            return null;
        }

        var rollbackNote = string.IsNullOrWhiteSpace(note)
            ? $"Revert to version {source.Id:N}"
            : $"Revert to version {source.Id:N}: {note}";

        var newSnapshot = new ConfigVersion
        {
            EntityType = source.EntityType,
            EntityId = source.EntityId,
            PayloadJson = source.PayloadJson,
            ChangedByUserId = actorUserId,
            ChangedAtUtc = DateTime.UtcNow,
            Note = rollbackNote
        };
        _db.ConfigVersions.Add(newSnapshot);

        var applied = false;
        string? reason = "no_reverter_registered";

        if (_reverters.TryGetValue(source.EntityType, out var reverter))
        {
            try
            {
                await reverter.ApplyAsync(source.EntityId, source.PayloadJson, ct);
                applied = true;
                reason = null;
            }
            catch (Exception ex)
            {
                applied = false;
                reason = $"reverter_failed: {ex.Message}";
            }
        }

        await _db.SaveChangesAsync(ct);

        return new RevertOutcome(
            applied,
            reason,
            applied ? newSnapshot.Id : null,
            source.Id,
            source.EntityType,
            source.EntityId);
    }
}
