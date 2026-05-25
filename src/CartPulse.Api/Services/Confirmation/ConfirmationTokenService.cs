using System.Collections.Concurrent;

namespace CartPulse.Api.Services.Confirmation;

public enum ConfirmationValidationStatus
{
    Valid = 0,
    Missing = 1,
    Unknown = 2,
    Expired = 3,
    UserMismatch = 4,
    ActionMismatch = 5
}

public sealed record IssuedConfirmation(string Token, string ActionSignature, DateTime ExpiresUtc);

public sealed record ConfirmationValidationResult(
    ConfirmationValidationStatus Status,
    string? ActionSignature = null,
    Guid? UserId = null);

public sealed record CancelConfirmationResult(bool Cancelled, string? ActionSignature, Guid? UserId);

public interface IConfirmationTokenService
{
    int LifetimeSeconds { get; }
    IssuedConfirmation Issue(Guid userId, string actionSignature);
    ConfirmationValidationResult Validate(string? token, Guid userId, string actionSignature, bool consume);
    CancelConfirmationResult Cancel(string token);
}

public sealed class ConfirmationTokenService : IConfirmationTokenService
{
    public const int DefaultLifetimeSeconds = 60;

    public int LifetimeSeconds { get; }

    private readonly ConcurrentDictionary<string, Entry> _tokens = new();

    public ConfirmationTokenService()
    {
        LifetimeSeconds = DefaultLifetimeSeconds;
    }

    public IssuedConfirmation Issue(Guid userId, string actionSignature)
    {
        if (string.IsNullOrWhiteSpace(actionSignature))
        {
            throw new ArgumentException("actionSignature is required.", nameof(actionSignature));
        }

        Sweep(DateTime.UtcNow);

        var token = Guid.NewGuid().ToString("N");
        var expiresUtc = DateTime.UtcNow.AddSeconds(LifetimeSeconds);
        _tokens[token] = new Entry(userId, actionSignature.Trim(), expiresUtc);
        return new IssuedConfirmation(token, actionSignature.Trim(), expiresUtc);
    }

    public ConfirmationValidationResult Validate(string? token, Guid userId, string actionSignature, bool consume)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return new ConfirmationValidationResult(ConfirmationValidationStatus.Missing);
        }

        if (!_tokens.TryGetValue(token, out var entry))
        {
            return new ConfirmationValidationResult(ConfirmationValidationStatus.Unknown);
        }

        var nowUtc = DateTime.UtcNow;
        if (entry.ExpiresUtc < nowUtc)
        {
            _tokens.TryRemove(token, out _);
            return new ConfirmationValidationResult(ConfirmationValidationStatus.Expired, entry.ActionSignature, entry.UserId);
        }

        if (entry.UserId != userId)
        {
            return new ConfirmationValidationResult(ConfirmationValidationStatus.UserMismatch, entry.ActionSignature, entry.UserId);
        }

        if (!string.Equals(entry.ActionSignature, actionSignature, StringComparison.OrdinalIgnoreCase))
        {
            return new ConfirmationValidationResult(ConfirmationValidationStatus.ActionMismatch, entry.ActionSignature, entry.UserId);
        }

        if (consume)
        {
            // Single-use: removing returns the canonical "valid then consumed" state.
            if (!_tokens.TryRemove(token, out _))
            {
                return new ConfirmationValidationResult(ConfirmationValidationStatus.Unknown, entry.ActionSignature, entry.UserId);
            }
        }

        return new ConfirmationValidationResult(ConfirmationValidationStatus.Valid, entry.ActionSignature, entry.UserId);
    }

    public CancelConfirmationResult Cancel(string token)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return new CancelConfirmationResult(false, null, null);
        }

        if (_tokens.TryRemove(token, out var entry))
        {
            return new CancelConfirmationResult(true, entry.ActionSignature, entry.UserId);
        }

        return new CancelConfirmationResult(false, null, null);
    }

    private void Sweep(DateTime nowUtc)
    {
        foreach (var pair in _tokens)
        {
            if (pair.Value.ExpiresUtc < nowUtc)
            {
                _tokens.TryRemove(pair.Key, out _);
            }
        }
    }

    private sealed record Entry(Guid UserId, string ActionSignature, DateTime ExpiresUtc);
}
