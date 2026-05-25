using CartPulse.Shared.Dtos.Merchandising;
using CartPulse.Shared.Dtos.Versions;

namespace CartPulse.Client.Services;

public sealed class CampaignClient
{
    private readonly ApiClient _api;

    public CampaignClient(ApiClient api)
    {
        _api = api;
    }

    // ----- Campaigns -----

    public async Task<List<CampaignResponse>> ListCampaignsAsync(bool? activeOnly = null, CancellationToken ct = default)
    {
        var url = activeOnly.HasValue ? $"api/campaigns?activeOnly={activeOnly.Value.ToString().ToLowerInvariant()}" : "api/campaigns";
        var result = await _api.GetJsonAsync<List<CampaignResponse>>(url, ct);
        return result.Value ?? new List<CampaignResponse>();
    }

    public Task<ApiResult<CampaignResponse>> CreateCampaignAsync(CreateCampaignRequest request, CancellationToken ct = default)
        => _api.SendJsonAsync<CreateCampaignRequest, CampaignResponse>(HttpMethod.Post, "api/campaigns", request, ct);

    public Task<ApiResult<CampaignResponse>> UpdateCampaignAsync(Guid id, UpdateCampaignRequest request, CancellationToken ct = default)
        => _api.SendJsonAsync<UpdateCampaignRequest, CampaignResponse>(HttpMethod.Put, $"api/campaigns/{id}", request, ct);

    public async Task<bool> DeleteCampaignAsync(Guid id, CancellationToken ct = default)
    {
        var result = await _api.SendJsonAsync<object, object>(HttpMethod.Delete, $"api/campaigns/{id}", null, ct);
        return result.IsSuccess;
    }

    // ----- Slots -----

    public async Task<List<SlotResponse>> ListSlotsAsync(Guid? campaignId, string? channel, CancellationToken ct = default)
    {
        var url = "api/slots";
        var args = new List<string>();
        if (campaignId.HasValue) args.Add($"campaignId={campaignId.Value}");
        if (!string.IsNullOrWhiteSpace(channel)) args.Add($"channel={Uri.EscapeDataString(channel!)}");
        if (args.Count > 0) url += "?" + string.Join("&", args);
        var result = await _api.GetJsonAsync<List<SlotResponse>>(url, ct);
        return result.Value ?? new List<SlotResponse>();
    }

    public Task<ApiResult<SlotResponse>> CreateSlotAsync(CreateSlotRequest request, CancellationToken ct = default)
        => _api.SendJsonAsync<CreateSlotRequest, SlotResponse>(HttpMethod.Post, "api/slots", request, ct);

    public Task<ApiResult<SlotResponse>> UpdateSlotAsync(Guid id, UpdateSlotRequest request, CancellationToken ct = default)
        => _api.SendJsonAsync<UpdateSlotRequest, SlotResponse>(HttpMethod.Put, $"api/slots/{id}", request, ct);

    public async Task<bool> DeleteSlotAsync(Guid id, CancellationToken ct = default)
    {
        var result = await _api.SendJsonAsync<object, object>(HttpMethod.Delete, $"api/slots/{id}", null, ct);
        return result.IsSuccess;
    }

    // ----- Ad Placements -----

    public async Task<List<AdPlacementResponse>> ListAdsAsync(Guid? campaignId, string? channel, CancellationToken ct = default)
    {
        var url = "api/slots/ads";
        var args = new List<string>();
        if (campaignId.HasValue) args.Add($"campaignId={campaignId.Value}");
        if (!string.IsNullOrWhiteSpace(channel)) args.Add($"channel={Uri.EscapeDataString(channel!)}");
        if (args.Count > 0) url += "?" + string.Join("&", args);
        var result = await _api.GetJsonAsync<List<AdPlacementResponse>>(url, ct);
        return result.Value ?? new List<AdPlacementResponse>();
    }

    public Task<ApiResult<AdPlacementResponse>> CreateAdAsync(CreateAdPlacementRequest request, CancellationToken ct = default)
        => _api.SendJsonAsync<CreateAdPlacementRequest, AdPlacementResponse>(HttpMethod.Post, "api/slots/ads", request, ct);

    public Task<ApiResult<AdPlacementResponse>> UpdateAdAsync(Guid id, UpdateAdPlacementRequest request, CancellationToken ct = default)
        => _api.SendJsonAsync<UpdateAdPlacementRequest, AdPlacementResponse>(HttpMethod.Put, $"api/slots/ads/{id}", request, ct);

    public async Task<bool> DeleteAdAsync(Guid id, CancellationToken ct = default)
    {
        var result = await _api.SendJsonAsync<object, object>(HttpMethod.Delete, $"api/slots/ads/{id}", null, ct);
        return result.IsSuccess;
    }

    // ----- Flash Sales -----

    public async Task<List<FlashSaleResponse>> ListFlashSalesAsync(Guid? campaignId, bool activeOnly, CancellationToken ct = default)
    {
        var url = $"api/flashsales?activeOnly={activeOnly.ToString().ToLowerInvariant()}";
        if (campaignId.HasValue) url += $"&campaignId={campaignId.Value}";
        var result = await _api.GetJsonAsync<List<FlashSaleResponse>>(url, ct);
        return result.Value ?? new List<FlashSaleResponse>();
    }

    public Task<ApiResult<FlashSaleResponse>> CreateFlashSaleAsync(CreateFlashSaleRequest request, CancellationToken ct = default)
        => _api.SendJsonAsync<CreateFlashSaleRequest, FlashSaleResponse>(HttpMethod.Post, "api/flashsales", request, ct);

    public Task<ApiResult<FlashSaleResponse>> UpdateFlashSaleAsync(Guid id, UpdateFlashSaleRequest request, CancellationToken ct = default)
        => _api.SendJsonAsync<UpdateFlashSaleRequest, FlashSaleResponse>(HttpMethod.Put, $"api/flashsales/{id}", request, ct);

    public async Task<bool> DeleteFlashSaleAsync(Guid id, CancellationToken ct = default)
    {
        var result = await _api.SendJsonAsync<object, object>(HttpMethod.Delete, $"api/flashsales/{id}", null, ct);
        return result.IsSuccess;
    }

    // ----- Tag Sort Rules -----

    public async Task<List<TagSortRuleResponse>> ListTagSortRulesAsync(string? channel, CancellationToken ct = default)
    {
        var url = string.IsNullOrWhiteSpace(channel)
            ? "api/storefront/tag-sort-rules"
            : $"api/storefront/tag-sort-rules?channel={Uri.EscapeDataString(channel!)}";
        var result = await _api.GetJsonAsync<List<TagSortRuleResponse>>(url, ct);
        return result.Value ?? new List<TagSortRuleResponse>();
    }

    public Task<ApiResult<TagSortRuleResponse>> CreateTagSortRuleAsync(CreateTagSortRuleRequest request, CancellationToken ct = default)
        => _api.SendJsonAsync<CreateTagSortRuleRequest, TagSortRuleResponse>(HttpMethod.Post, "api/storefront/tag-sort-rules", request, ct);

    public Task<ApiResult<TagSortRuleResponse>> UpdateTagSortRuleAsync(Guid id, UpdateTagSortRuleRequest request, CancellationToken ct = default)
        => _api.SendJsonAsync<UpdateTagSortRuleRequest, TagSortRuleResponse>(HttpMethod.Put, $"api/storefront/tag-sort-rules/{id}", request, ct);

    public async Task<bool> DeleteTagSortRuleAsync(Guid id, CancellationToken ct = default)
    {
        var result = await _api.SendJsonAsync<object, object>(HttpMethod.Delete, $"api/storefront/tag-sort-rules/{id}", null, ct);
        return result.IsSuccess;
    }

    // ----- Storefront Preview -----

    public async Task<StorefrontPreviewResponse?> GetPreviewAsync(string channel, string? visitorId, CancellationToken ct = default)
    {
        var url = $"api/storefront/preview/{Uri.EscapeDataString(channel)}";
        if (!string.IsNullOrWhiteSpace(visitorId)) url += $"?visitorId={Uri.EscapeDataString(visitorId!)}";
        var result = await _api.GetJsonAsync<StorefrontPreviewResponse>(url, ct);
        return result.Value;
    }

    // ----- Versions (Module 8) + Revert (Module 9 confirmation) -----

    public async Task<List<VersionSummary>> ListVersionsAsync(string entityType, string entityId, CancellationToken ct = default)
    {
        var url = $"api/versions?entityType={Uri.EscapeDataString(entityType)}&entityId={Uri.EscapeDataString(entityId)}";
        var result = await _api.GetJsonAsync<List<VersionSummary>>(url, ct);
        return result.Value ?? new List<VersionSummary>();
    }

    public async Task<VersionDiffResponse?> GetDiffAsync(Guid versionId, CancellationToken ct = default)
    {
        var result = await _api.GetJsonAsync<VersionDiffResponse>($"api/versions/{versionId}/diff", ct);
        return result.Value;
    }

    public Task<ApiResult<RevertResponse>> RevertAsync(Guid versionId, string confirmationToken, string? note, CancellationToken ct = default)
        => _api.SendJsonAsync<RevertRequest, RevertResponse>(
            HttpMethod.Post,
            $"api/versions/{versionId}/revert",
            new RevertRequest { Note = note },
            ct,
            confirmationToken);
}
