namespace CartPulse.Api.Models;

/// <summary>
/// Per-user read receipt for broadcast notifications (Notification.TargetUserId is null).
/// Existence of a row means the listed user has read the listed broadcast.
/// Direct (per-user) notifications continue to use Notification.Read / Notification.ReadAtUtc.
/// </summary>
public class NotificationRead
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid NotificationId { get; set; }
    public Guid UserId { get; set; }
    public DateTime ReadAtUtc { get; set; } = DateTime.UtcNow;

    public Notification? Notification { get; set; }
}
