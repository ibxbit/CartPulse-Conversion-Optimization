using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using CartPulse.Client.Auth;
using CartPulse.Shared.Dtos.Auth;
using CartPulse.Shared.Dtos.Notifications;

namespace CartPulse.Client.Services;

public sealed record ClientMenuItem(
    string Key,
    string Label,
    string Path,
    string? Icon,
    IReadOnlyList<ClientMenuItem>? Children);

public sealed record ClientMenuResponse(
    string Role,
    IReadOnlyList<ClientMenuItem> Items);

public sealed record ApiResult<T>(
    bool IsSuccess,
    HttpStatusCode StatusCode,
    T? Value,
    string? ErrorBody);

public sealed record ConfirmationToken(
    string Token,
    string ActionSignature,
    DateTime ExpiresUtc,
    int LifetimeSeconds);

public sealed class ApiClient
{
    public const string ConfirmationHeader = "X-Confirmation-Token";

    // Mirror the API's JSON contract: enums are exchanged as their
    // case-insensitive string names (e.g. `"role": "Admin"`). Without the
    // string converter, deserializing a 200 LoginResponse fails with
    // JsonException — which `ToResultAsync` swallows by returning
    // `IsSuccess = true` + `Value = null`, and the Login page then shows
    // "Invalid username or password" even on a correct credential.
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters =
        {
            new JsonStringEnumConverter(allowIntegerValues: true)
        }
    };

    private readonly HttpClient _http;
    private readonly JwtAuthenticationStateProvider _auth;

    public ApiClient(HttpClient http, JwtAuthenticationStateProvider auth)
    {
        _http = http;
        _auth = auth;
    }

    public HttpClient Http => _http;

    // ----- Auth -----

    public async Task<ApiResult<LoginResponse>> LoginAsync(LoginRequest request, CancellationToken ct = default)
    {
        using var response = await _http.PostAsJsonAsync("api/auth/login", request, JsonOptions, ct);
        return await ToResultAsync<LoginResponse>(response, ct);
    }

    public async Task<bool> LogoutAsync(CancellationToken ct = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/auth/logout");
        await ApplyAuthAsync(request);
        try
        {
            using var response = await _http.SendAsync(request, ct);
            return response.IsSuccessStatusCode;
        }
        catch
        {
            return false;
        }
    }

    // ----- Menu -----

    public async Task<ClientMenuResponse?> GetMenuAsync(CancellationToken ct = default)
    {
        var result = await GetJsonAsync<ClientMenuResponse>("api/menu", ct);
        return result.Value;
    }

    // ----- Notifications (Module 19) -----

    public Task<ApiResult<NotificationListResponse>> GetNotificationsAsync(bool unreadOnly = true, int? take = null, CancellationToken ct = default)
    {
        var url = $"api/notifications?unreadOnly={unreadOnly.ToString().ToLowerInvariant()}";
        if (take.HasValue) url += $"&take={take.Value}";
        return GetJsonAsync<NotificationListResponse>(url, ct);
    }

    public Task<ApiResult<MarkReadResponse>> MarkNotificationReadAsync(Guid id, CancellationToken ct = default)
        => SendJsonAsync<object, MarkReadResponse>(HttpMethod.Post, $"api/notifications/{id}/read", body: null, ct);

    public Task<ApiResult<MarkReadResponse>> MarkAllNotificationsReadAsync(CancellationToken ct = default)
        => SendJsonAsync<object, MarkReadResponse>(HttpMethod.Post, "api/notifications/read-all", body: null, ct);

    // ----- Confirmation tokens (Module 9) -----

    public async Task<ConfirmationToken?> RequestConfirmationAsync(string actionSignature, CancellationToken ct = default)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "api/confirmations")
        {
            Content = JsonContent.Create(new { actionSignature })
        };
        await ApplyAuthAsync(request);
        using var response = await _http.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode) return null;

        using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
        var root = doc.RootElement;
        return new ConfirmationToken(
            root.GetProperty("confirmationToken").GetString() ?? string.Empty,
            root.GetProperty("actionSignature").GetString() ?? actionSignature,
            root.GetProperty("expiresUtc").GetDateTime(),
            root.TryGetProperty("lifetimeSeconds", out var ls) ? ls.GetInt32() : 60);
    }

    public async Task<bool> CancelConfirmationAsync(string token, CancellationToken ct = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Delete, $"api/confirmations/{token}");
        await ApplyAuthAsync(request);
        try
        {
            using var response = await _http.SendAsync(request, ct);
            return response.IsSuccessStatusCode;
        }
        catch
        {
            return false;
        }
    }

    // ----- Generic helpers -----

    public async Task<ApiResult<T>> GetJsonAsync<T>(string url, CancellationToken ct = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        await ApplyAuthAsync(request);
        using var response = await _http.SendAsync(request, ct);
        return await ToResultAsync<T>(response, ct);
    }

    // Auth-aware binary GET. Used to fetch PDF reports: the download endpoint
    // is [Authorize], so a plain <a href> navigation can't reach it — the
    // browser does not attach a Bearer token to navigations. The SPA fetches
    // here, then triggers a Blob save via JS interop.
    public async Task<ApiResult<byte[]>> GetBytesAsync(string url, CancellationToken ct = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        await ApplyAuthAsync(request);
        using var response = await _http.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
        {
            string? body = null;
            try { body = await response.Content.ReadAsStringAsync(ct); } catch { }
            return new ApiResult<byte[]>(false, response.StatusCode, default, body);
        }
        var bytes = await response.Content.ReadAsByteArrayAsync(ct);
        return new ApiResult<byte[]>(true, response.StatusCode, bytes, null);
    }

    public async Task<ApiResult<TResp>> SendJsonAsync<TReq, TResp>(
        HttpMethod method,
        string url,
        TReq? body,
        CancellationToken ct = default,
        string? confirmationToken = null)
    {
        using var request = new HttpRequestMessage(method, url);
        if (body is not null) request.Content = JsonContent.Create(body, options: JsonOptions);
        if (!string.IsNullOrWhiteSpace(confirmationToken))
        {
            request.Headers.Remove(ConfirmationHeader);
            request.Headers.Add(ConfirmationHeader, confirmationToken);
        }
        await ApplyAuthAsync(request);
        using var response = await _http.SendAsync(request, ct);
        return await ToResultAsync<TResp>(response, ct);
    }

    private async Task ApplyAuthAsync(HttpRequestMessage request)
    {
        var token = await _auth.GetTokenAsync();
        if (!string.IsNullOrEmpty(token))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }
    }

    private static async Task<ApiResult<T>> ToResultAsync<T>(HttpResponseMessage response, CancellationToken ct)
    {
        if (response.IsSuccessStatusCode)
        {
            T? value = default;
            if (response.Content.Headers.ContentLength != 0)
            {
                try
                {
                    value = await response.Content.ReadFromJsonAsync<T>(JsonOptions, ct);
                }
                catch (JsonException ex)
                {
                    // A 2xx with an unparseable body is a contract mismatch, not a
                    // success. Surfacing it as IsSuccess=false makes the UI show
                    // the underlying error instead of masquerading it as
                    // "Invalid username or password."
                    return new ApiResult<T>(false, response.StatusCode, default, ex.Message);
                }
            }
            return new ApiResult<T>(true, response.StatusCode, value, null);
        }

        string? body = null;
        try { body = await response.Content.ReadAsStringAsync(ct); } catch { }
        return new ApiResult<T>(false, response.StatusCode, default, body);
    }
}
