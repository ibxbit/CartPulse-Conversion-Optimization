using System.Text.Json;
using CartPulse.Shared.Dtos.Notifications;
using CartPulse.Shared.Dtos.Rules;
using CartPulse.Shared.Dtos.Users;
using CartPulse.Shared.Dtos.Versions;
using CartPulse.Shared.Enums;

namespace CartPulse.Client.Services;

public sealed class AdminClient
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly ApiClient _api;

    public AdminClient(ApiClient api)
    {
        _api = api;
    }

    // ----- Users (Module 5) -----

    public async Task<List<UserResponse>> ListUsersAsync(CancellationToken ct = default)
    {
        var result = await _api.GetJsonAsync<List<UserResponse>>("api/users", ct);
        return result.Value ?? new List<UserResponse>();
    }

    public Task<ApiResult<UserResponse>> CreateUserAsync(CreateUserRequest request, CancellationToken ct = default)
        => _api.SendJsonAsync<CreateUserRequest, UserResponse>(HttpMethod.Post, "api/users", request, ct);

    public Task<ApiResult<UserResponse>> UpdateRoleAsync(Guid id, UserRole role, CancellationToken ct = default)
        => _api.SendJsonAsync<UpdateRoleRequest, UserResponse>(
            HttpMethod.Put, $"api/users/{id}/role", new UpdateRoleRequest { Role = role }, ct);

    public Task<ApiResult<UserResponse>> ResetPasswordAsync(Guid id, string newPassword, CancellationToken ct = default)
        => _api.SendJsonAsync<ResetPasswordRequest, UserResponse>(
            HttpMethod.Put, $"api/users/{id}/password", new ResetPasswordRequest { NewPassword = newPassword }, ct);

    public Task<ApiResult<UserResponse>> DeactivateUserAsync(Guid id, CancellationToken ct = default)
        => _api.SendJsonAsync<object, UserResponse>(HttpMethod.Post, $"api/users/{id}/deactivate", null, ct);

    // ----- Abandonment Rules (Module 12) -----

    public async Task<List<RuleResponse>> ListRulesAsync(AbandonmentCategory? category = null, bool? activeOnly = null, CancellationToken ct = default)
    {
        var args = new List<string>();
        if (category.HasValue) args.Add($"category={category.Value}");
        if (activeOnly.HasValue) args.Add($"activeOnly={activeOnly.Value.ToString().ToLowerInvariant()}");
        var url = "api/rules" + (args.Count > 0 ? "?" + string.Join("&", args) : "");
        var result = await _api.GetJsonAsync<List<RuleResponse>>(url, ct);
        return result.Value ?? new List<RuleResponse>();
    }

    public Task<ApiResult<RuleResponse>> CreateRuleAsync(CreateRuleRequest request, CancellationToken ct = default)
        => _api.SendJsonAsync<CreateRuleRequest, RuleResponse>(HttpMethod.Post, "api/rules", request, ct);

    public Task<ApiResult<RuleResponse>> UpdateRuleAsync(Guid id, UpdateRuleRequest request, CancellationToken ct = default)
        => _api.SendJsonAsync<UpdateRuleRequest, RuleResponse>(HttpMethod.Put, $"api/rules/{id}", request, ct);

    public async Task<bool> DeleteRuleAsync(Guid id, CancellationToken ct = default)
    {
        var result = await _api.SendJsonAsync<object, object>(HttpMethod.Delete, $"api/rules/{id}", null, ct);
        return result.IsSuccess;
    }

    public Task<ApiResult<JsonElement>> BulkDeleteRulesAsync(List<Guid> ruleIds, string confirmationToken, CancellationToken ct = default)
        => _api.SendJsonAsync<BulkDeleteRulesRequest, JsonElement>(
            HttpMethod.Post,
            "api/rules/bulk-delete",
            new BulkDeleteRulesRequest { RuleIds = ruleIds },
            ct,
            confirmationToken);

    // ----- Audit (Module 6) -----

    public sealed record AuditQueryResponse(int Count, int PageSize, string? Timezone, string? TimeFormat, List<AuditEntry> Items);

    public async Task<AuditQueryResponse?> QueryAuditAsync(
        DateTime? from = null,
        DateTime? to = null,
        string? user = null,
        string? resource = null,
        int? take = null,
        CancellationToken ct = default)
    {
        var args = new List<string>();
        if (from.HasValue) args.Add($"from={Uri.EscapeDataString(from.Value.ToString("o"))}");
        if (to.HasValue) args.Add($"to={Uri.EscapeDataString(to.Value.ToString("o"))}");
        if (!string.IsNullOrWhiteSpace(user)) args.Add($"user={Uri.EscapeDataString(user!)}");
        if (!string.IsNullOrWhiteSpace(resource)) args.Add($"resource={Uri.EscapeDataString(resource!)}");
        if (take.HasValue) args.Add($"take={take.Value}");
        var url = "api/audit" + (args.Count > 0 ? "?" + string.Join("&", args) : "");

        var result = await _api.GetJsonAsync<JsonElement>(url, ct);
        if (!result.IsSuccess) return null;

        var root = result.Value;
        var items = new List<AuditEntry>();
        if (root.TryGetProperty("items", out var arr) && arr.ValueKind == JsonValueKind.Array)
        {
            foreach (var element in arr.EnumerateArray())
            {
                try { var entry = element.Deserialize<AuditEntry>(JsonOptions); if (entry is not null) items.Add(entry); }
                catch (JsonException) { }
            }
        }
        return new AuditQueryResponse(
            root.TryGetProperty("count", out var cnt) ? cnt.GetInt32() : items.Count,
            root.TryGetProperty("pageSize", out var ps) ? ps.GetInt32() : items.Count,
            root.TryGetProperty("timezone", out var tz) ? tz.GetString() : null,
            root.TryGetProperty("timeFormat", out var tf) ? tf.GetString() : null,
            items);
    }

    // ----- Notifications (Module 19) -----

    public Task<ApiResult<NotificationListResponse>> ListNotificationsAsync(bool unreadOnly, int take = 100, CancellationToken ct = default)
        => _api.GetNotificationsAsync(unreadOnly, take, ct);

    public Task<ApiResult<MarkReadResponse>> MarkReadAsync(Guid id, CancellationToken ct = default)
        => _api.MarkNotificationReadAsync(id, ct);

    public Task<ApiResult<MarkReadResponse>> MarkAllReadAsync(CancellationToken ct = default)
        => _api.MarkAllNotificationsReadAsync(ct);

    // ----- Versions (Module 8) + Revert (Module 9 confirmation) -----

    public async Task<List<VersionSummary>> ListVersionsAsync(string? entityType = null, string? entityId = null, int take = 200, CancellationToken ct = default)
    {
        var args = new List<string> { $"take={take}" };
        if (!string.IsNullOrWhiteSpace(entityType)) args.Add($"entityType={Uri.EscapeDataString(entityType!)}");
        if (!string.IsNullOrWhiteSpace(entityId)) args.Add($"entityId={Uri.EscapeDataString(entityId!)}");
        var url = "api/versions?" + string.Join("&", args);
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
