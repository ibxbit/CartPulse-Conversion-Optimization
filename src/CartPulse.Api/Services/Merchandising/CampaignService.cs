using System.Text.Json;
using CartPulse.Api.Data;
using CartPulse.Api.Models;
using CartPulse.Api.Services.Versioning;
using CartPulse.Shared.Dtos.Merchandising;
using Microsoft.EntityFrameworkCore;

namespace CartPulse.Api.Services.Merchandising;

public enum MerchStatus
{
    Success = 0,
    NotFound = 1,
    Conflict = 2,
    Validation = 3
}

public sealed record MerchResult<T>(
    MerchStatus Status,
    string? ErrorCode = null,
    string? Message = null,
    T? Payload = default);

public interface ICampaignService
{
    Task<List<CampaignResponse>> ListAsync(bool? activeOnly, CancellationToken ct);
    Task<CampaignResponse?> GetAsync(Guid id, CancellationToken ct);
    Task<MerchResult<CampaignResponse>> CreateAsync(CreateCampaignRequest request, Guid? actorId, CancellationToken ct);
    Task<MerchResult<CampaignResponse>> UpdateAsync(Guid id, UpdateCampaignRequest request, Guid? actorId, CancellationToken ct);
    Task<MerchResult<CampaignResponse>> DeleteAsync(Guid id, Guid? actorId, CancellationToken ct);
}

public sealed class CampaignService : ICampaignService
{
    public const string EntityType = "Campaign";

    private readonly AppDbContext _db;
    private readonly IConfigVersionService _versions;

    public CampaignService(AppDbContext db, IConfigVersionService versions)
    {
        _db = db;
        _versions = versions;
    }

    public async Task<List<CampaignResponse>> ListAsync(bool? activeOnly, CancellationToken ct)
    {
        var q = _db.Campaigns.AsNoTracking();
        if (activeOnly == true) q = q.Where(c => c.Active);
        return await q.OrderBy(c => c.Name).Select(c => Map(c)).ToListAsync(ct);
    }

    public async Task<CampaignResponse?> GetAsync(Guid id, CancellationToken ct)
    {
        var c = await _db.Campaigns.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        return c is null ? null : Map(c);
    }

    public async Task<MerchResult<CampaignResponse>> CreateAsync(CreateCampaignRequest request, Guid? actorId, CancellationToken ct)
    {
        if (request.EndUtc <= request.StartUtc)
        {
            return new MerchResult<CampaignResponse>(MerchStatus.Validation, "invalid_window", "EndUtc must be greater than StartUtc.");
        }
        var name = request.Name.Trim();
        if (await _db.Campaigns.AnyAsync(c => c.Name == name, ct))
        {
            return new MerchResult<CampaignResponse>(MerchStatus.Conflict, "name_taken", "A campaign with that name already exists.");
        }

        var nowUtc = DateTime.UtcNow;
        var campaign = new Campaign
        {
            Name = name,
            Description = request.Description,
            StartUtc = ToUtc(request.StartUtc),
            EndUtc = ToUtc(request.EndUtc),
            Active = request.Active,
            CreatedAtUtc = nowUtc,
            UpdatedAtUtc = nowUtc
        };
        _db.Campaigns.Add(campaign);
        await _db.SaveChangesAsync(ct);
        await _versions.SnapshotAsync(EntityType, campaign.Id.ToString(), Serialize(campaign), actorId, "create", ct);
        return new MerchResult<CampaignResponse>(MerchStatus.Success, Payload: Map(campaign));
    }

    public async Task<MerchResult<CampaignResponse>> UpdateAsync(Guid id, UpdateCampaignRequest request, Guid? actorId, CancellationToken ct)
    {
        if (request.EndUtc <= request.StartUtc)
        {
            return new MerchResult<CampaignResponse>(MerchStatus.Validation, "invalid_window", "EndUtc must be greater than StartUtc.");
        }
        var campaign = await _db.Campaigns.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (campaign is null)
        {
            return new MerchResult<CampaignResponse>(MerchStatus.NotFound, "campaign_not_found");
        }
        var name = request.Name.Trim();
        if (campaign.Name != name && await _db.Campaigns.AnyAsync(c => c.Name == name && c.Id != id, ct))
        {
            return new MerchResult<CampaignResponse>(MerchStatus.Conflict, "name_taken", "A campaign with that name already exists.");
        }

        campaign.Name = name;
        campaign.Description = request.Description;
        campaign.StartUtc = ToUtc(request.StartUtc);
        campaign.EndUtc = ToUtc(request.EndUtc);
        campaign.Active = request.Active;
        campaign.UpdatedAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);
        await _versions.SnapshotAsync(EntityType, campaign.Id.ToString(), Serialize(campaign), actorId, "update", ct);
        return new MerchResult<CampaignResponse>(MerchStatus.Success, Payload: Map(campaign));
    }

    public async Task<MerchResult<CampaignResponse>> DeleteAsync(Guid id, Guid? actorId, CancellationToken ct)
    {
        var campaign = await _db.Campaigns.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (campaign is null)
        {
            return new MerchResult<CampaignResponse>(MerchStatus.NotFound, "campaign_not_found");
        }
        var snapshot = Serialize(campaign);
        _db.Campaigns.Remove(campaign);
        await _db.SaveChangesAsync(ct);
        await _versions.SnapshotAsync(EntityType, id.ToString(), snapshot, actorId, "delete", ct);
        return new MerchResult<CampaignResponse>(MerchStatus.Success);
    }

    internal static CampaignResponse Map(Campaign c) => new()
    {
        Id = c.Id,
        Name = c.Name,
        Description = c.Description,
        StartUtc = c.StartUtc,
        EndUtc = c.EndUtc,
        Active = c.Active,
        CreatedAtUtc = c.CreatedAtUtc,
        UpdatedAtUtc = c.UpdatedAtUtc
    };

    internal static string Serialize(Campaign c) => JsonSerializer.Serialize(new
    {
        c.Id,
        c.Name,
        c.Description,
        c.StartUtc,
        c.EndUtc,
        c.Active
    });

    internal static DateTime ToUtc(DateTime input) => input.Kind switch
    {
        DateTimeKind.Utc => input,
        DateTimeKind.Local => input.ToUniversalTime(),
        _ => DateTime.SpecifyKind(input, DateTimeKind.Utc)
    };
}
