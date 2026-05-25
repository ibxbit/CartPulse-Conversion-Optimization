using CartPulse.Shared.Enums;

namespace CartPulse.Shared.Dtos.Notifications;

public class NotificationResponse
{
    public Guid Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public AlertSeverity Severity { get; set; }

    /// <summary>
    /// True iff the notification has been read by the requesting user.
    /// For directed notifications, mirrors the row's persisted Read flag.
    /// For broadcast notifications, mirrors the per-user NotificationRead receipt.
    /// </summary>
    public bool Read { get; set; }

    /// <summary>Canonical timestamp. Always UTC ISO-8601 — this is the storage format.</summary>
    public DateTime CreatedAtUtc { get; set; }

    /// <summary>
    /// Presentation-only string, server-local timezone, 12-hour clock
    /// (e.g., "2024-06-01 02:35:09 PM"). Not safe for parsing — use CreatedAtUtc.
    /// </summary>
    public string CreatedAtDisplay12h { get; set; } = string.Empty;

    /// <summary>
    /// [DEPRECATED — kept for backward compatibility with existing UI bindings.]
    /// Identical to <see cref="CreatedAtDisplay12h"/>. Prefer the new name to make
    /// the presentation-only nature explicit. Will be removed in a future release.
    /// </summary>
    public string CreatedAtServerLocal { get; set; } = string.Empty;

    /// <summary>UTC timestamp at which the requesting user marked the notification read.</summary>
    public DateTime? ReadAtUtc { get; set; }
    public string? Category { get; set; }
}

public class NotificationListResponse
{
    public int UnreadCount { get; set; }
    public int UnreadCap { get; set; }
    public int TotalReturned { get; set; }
    public List<NotificationResponse> Items { get; set; } = new();
}

public class MarkReadResponse
{
    public int Updated { get; set; }
    public int RemainingUnread { get; set; }
}
