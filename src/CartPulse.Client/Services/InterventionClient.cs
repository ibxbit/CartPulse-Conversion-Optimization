using CartPulse.Shared.Dtos.Canary;
using CartPulse.Shared.Dtos.Interventions;
using CartPulse.Shared.Enums;

namespace CartPulse.Client.Services;

public sealed class InterventionClient
{
    public const string EntityType = "Intervention";

    private readonly ApiClient _api;

    public InterventionClient(ApiClient api)
    {
        _api = api;
    }

    // ----- Interventions -----

    public async Task<List<InterventionResponse>> ListAsync(InterventionType? type = null, bool? activeOnly = null, CancellationToken ct = default)
    {
        var args = new List<string>();
        if (type.HasValue) args.Add($"type={type.Value}");
        if (activeOnly.HasValue) args.Add($"activeOnly={activeOnly.Value.ToString().ToLowerInvariant()}");
        var url = "api/interventions" + (args.Count > 0 ? "?" + string.Join("&", args) : "");
        var result = await _api.GetJsonAsync<List<InterventionResponse>>(url, ct);
        return result.Value ?? new List<InterventionResponse>();
    }

    public async Task<InterventionResponse?> GetAsync(Guid id, CancellationToken ct = default)
    {
        var result = await _api.GetJsonAsync<InterventionResponse>($"api/interventions/{id}", ct);
        return result.Value;
    }

    public Task<ApiResult<InterventionResponse>> CreateAsync(CreateInterventionRequest request, CancellationToken ct = default)
        => _api.SendJsonAsync<CreateInterventionRequest, InterventionResponse>(HttpMethod.Post, "api/interventions", request, ct);

    public Task<ApiResult<InterventionResponse>> UpdateAsync(Guid id, UpdateInterventionRequest request, CancellationToken ct = default)
        => _api.SendJsonAsync<UpdateInterventionRequest, InterventionResponse>(HttpMethod.Put, $"api/interventions/{id}", request, ct);

    public async Task<bool> DeleteAsync(Guid id, CancellationToken ct = default)
    {
        var result = await _api.SendJsonAsync<object, object>(HttpMethod.Delete, $"api/interventions/{id}", null, ct);
        return result.IsSuccess;
    }

    public Task<ApiResult<InterventionPreviewResponse>> PreviewAsync(Guid id, InterventionPreviewRequest request, CancellationToken ct = default)
        => _api.SendJsonAsync<InterventionPreviewRequest, InterventionPreviewResponse>(HttpMethod.Post, $"api/interventions/{id}/preview", request, ct);

    // ----- Canary (filtered to this intervention) -----

    public async Task<CanaryConfigResponse?> GetCanaryForInterventionAsync(Guid interventionId, CancellationToken ct = default)
    {
        var url = $"api/canary?entityType={Uri.EscapeDataString(EntityType)}";
        var result = await _api.GetJsonAsync<List<CanaryConfigResponse>>(url, ct);
        if (result.Value is null) return null;
        var key = interventionId.ToString();
        foreach (var c in result.Value)
        {
            if (string.Equals(c.EntityId, key, StringComparison.OrdinalIgnoreCase)) return c;
        }
        return null;
    }

    public Task<ApiResult<CanaryConfigResponse>> CreateCanaryAsync(CreateCanaryConfigRequest request, CancellationToken ct = default)
        => _api.SendJsonAsync<CreateCanaryConfigRequest, CanaryConfigResponse>(HttpMethod.Post, "api/canary", request, ct);

    public Task<ApiResult<CanaryConfigResponse>> UpdateCanaryAsync(Guid id, UpdateCanaryConfigRequest request, CancellationToken ct = default)
        => _api.SendJsonAsync<UpdateCanaryConfigRequest, CanaryConfigResponse>(HttpMethod.Put, $"api/canary/{id}", request, ct);

    public Task<ApiResult<CanaryConfigResponse>> StartCanaryAsync(Guid id, CancellationToken ct = default)
        => _api.SendJsonAsync<object, CanaryConfigResponse>(HttpMethod.Post, $"api/canary/{id}/start", null, ct);

    public Task<ApiResult<CanaryConfigResponse>> StopCanaryAsync(Guid id, CancellationToken ct = default)
        => _api.SendJsonAsync<object, CanaryConfigResponse>(HttpMethod.Post, $"api/canary/{id}/stop", null, ct);

    public Task<ApiResult<CanaryConfigResponse>> SetCanaryPercentageAsync(Guid id, int percentage, CancellationToken ct = default)
        => _api.SendJsonAsync<SetPercentageRequest, CanaryConfigResponse>(
            HttpMethod.Put,
            $"api/canary/{id}/percentage",
            new SetPercentageRequest { Percentage = percentage },
            ct);

    public Task<ApiResult<CanaryEvaluationResponse>> EvaluateCanaryAsync(Guid id, CancellationToken ct = default)
        => _api.SendJsonAsync<object, CanaryEvaluationResponse>(HttpMethod.Post, $"api/canary/{id}/evaluate", null, ct);
}
