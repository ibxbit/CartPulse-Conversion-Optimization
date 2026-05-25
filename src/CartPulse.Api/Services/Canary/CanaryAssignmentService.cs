using System.Security.Cryptography;
using System.Text;
using CartPulse.Api.Data;
using CartPulse.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace CartPulse.Api.Services.Canary;

public sealed record CanaryAssignmentResult(
    bool HasActiveCanary,
    bool InCanary,
    Guid? CanaryConfigId,
    Guid? AssignmentId);

public interface ICanaryAssignmentService
{
    Task<CanaryAssignmentResult> ResolveAsync(string entityType, string entityId, string visitorId, CancellationToken ct);
    Task<CanaryAssignment> AssignAsync(CanaryConfig config, string visitorId, CancellationToken ct);
}

public sealed class CanaryAssignmentService : ICanaryAssignmentService
{
    private readonly AppDbContext _db;

    public CanaryAssignmentService(AppDbContext db)
    {
        _db = db;
    }

    public async Task<CanaryAssignmentResult> ResolveAsync(string entityType, string entityId, string visitorId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(entityType) || string.IsNullOrWhiteSpace(entityId)
            || string.IsNullOrWhiteSpace(visitorId))
        {
            return new CanaryAssignmentResult(false, false, null, null);
        }

        var config = await _db.CanaryConfigs
            .FirstOrDefaultAsync(c => c.EntityType == entityType
                                       && c.EntityId == entityId
                                       && c.IsActive, ct);

        if (config is null)
        {
            return new CanaryAssignmentResult(false, false, null, null);
        }

        var assignment = await AssignAsync(config, visitorId, ct);
        return new CanaryAssignmentResult(true, assignment.InCanary, config.Id, assignment.Id);
    }

    public async Task<CanaryAssignment> AssignAsync(CanaryConfig config, string visitorId, CancellationToken ct)
    {
        var existing = await _db.CanaryAssignments
            .FirstOrDefaultAsync(a => a.CanaryConfigId == config.Id && a.VisitorId == visitorId, ct);

        if (existing is not null)
        {
            return existing;
        }

        // Sticky assignment by SHA-256 of (configId | visitorId) modulo 100.
        var bucket = (int)(StableHash($"{config.Id:N}|{visitorId}") % 100u);
        var inCanary = bucket < config.Percentage;

        var newAssignment = new CanaryAssignment
        {
            CanaryConfigId = config.Id,
            VisitorId = visitorId,
            InCanary = inCanary,
            VariantTag = inCanary ? "canary" : "control",
            AssignedAtUtc = DateTime.UtcNow
        };

        _db.CanaryAssignments.Add(newAssignment);
        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Lost a race against a concurrent insert with the same composite key.
            _db.Entry(newAssignment).State = EntityState.Detached;
            return await _db.CanaryAssignments
                .FirstAsync(a => a.CanaryConfigId == config.Id && a.VisitorId == visitorId, ct);
        }
        return newAssignment;
    }

    internal static uint StableHash(string input)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        return BitConverter.ToUInt32(bytes, 0);
    }
}
