using System.Text.Json;
using CartPulse.Shared.Dtos.Coupons;

namespace CartPulse.Client.Services;

public sealed record AuditEntry(
    Guid Id,
    Guid? ActorUserId,
    string ActorUsername,
    string Action,
    string ResourceType,
    string? ResourceId,
    string Outcome,
    DateTime AtUtc,
    string AtServerLocal,
    string AtServerLocalFull,
    string Timezone,
    string? Details);

public sealed class CouponClient
{
    public const string ResourceTypeName = "Coupons";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly ApiClient _api;

    public CouponClient(ApiClient api)
    {
        _api = api;
    }

    // ----- Coupons CRUD -----

    public async Task<List<CouponResponse>> ListAsync(Guid? campaignId = null, bool? activeOnly = null, CancellationToken ct = default)
    {
        var args = new List<string>();
        if (campaignId.HasValue) args.Add($"campaignId={campaignId.Value}");
        if (activeOnly.HasValue) args.Add($"activeOnly={activeOnly.Value.ToString().ToLowerInvariant()}");
        var url = "api/coupons" + (args.Count > 0 ? "?" + string.Join("&", args) : "");
        var result = await _api.GetJsonAsync<List<CouponResponse>>(url, ct);
        return result.Value ?? new List<CouponResponse>();
    }

    public async Task<CouponResponse?> GetAsync(Guid id, CancellationToken ct = default)
    {
        var result = await _api.GetJsonAsync<CouponResponse>($"api/coupons/{id}", ct);
        return result.Value;
    }

    public async Task<CouponResponse?> GetByCodeAsync(string code, CancellationToken ct = default)
    {
        var result = await _api.GetJsonAsync<CouponResponse>($"api/coupons/by-code/{Uri.EscapeDataString(code)}", ct);
        return result.Value;
    }

    public Task<ApiResult<CouponResponse>> CreateAsync(CreateCouponRequest request, CancellationToken ct = default)
        => _api.SendJsonAsync<CreateCouponRequest, CouponResponse>(HttpMethod.Post, "api/coupons", request, ct);

    public Task<ApiResult<CouponResponse>> UpdateAsync(Guid id, UpdateCouponRequest request, CancellationToken ct = default)
        => _api.SendJsonAsync<UpdateCouponRequest, CouponResponse>(HttpMethod.Put, $"api/coupons/{id}", request, ct);

    public async Task<bool> DeleteAsync(Guid id, CancellationToken ct = default)
    {
        var result = await _api.SendJsonAsync<object, object>(HttpMethod.Delete, $"api/coupons/{id}", null, ct);
        return result.IsSuccess;
    }

    // ----- Redeem -----

    public Task<ApiResult<CouponRedeemResponse>> RedeemAsync(string code, CouponRedeemRequest request, CancellationToken ct = default)
        => _api.SendJsonAsync<CouponRedeemRequest, CouponRedeemResponse>(
            HttpMethod.Post,
            $"api/coupons/{Uri.EscapeDataString(code)}/redeem",
            request,
            ct);

    // ----- Audit (Module 6) — filtered to coupons resource -----

    public async Task<List<AuditEntry>> GetCouponAuditAsync(Guid? couponId = null, int take = 200, CancellationToken ct = default)
    {
        var url = $"api/audit?resource={ResourceTypeName}&take={take}";
        var result = await _api.GetJsonAsync<JsonElement>(url, ct);
        if (!result.IsSuccess) return new List<AuditEntry>();

        var items = new List<AuditEntry>();
        if (!result.Value.TryGetProperty("items", out var arr) || arr.ValueKind != JsonValueKind.Array)
        {
            return items;
        }

        foreach (var element in arr.EnumerateArray())
        {
            try
            {
                var entry = element.Deserialize<AuditEntry>(JsonOptions);
                if (entry is null) continue;
                if (couponId.HasValue
                    && !string.Equals(entry.ResourceId, couponId.Value.ToString(), StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                items.Add(entry);
            }
            catch (JsonException) { }
        }
        return items;
    }
}
