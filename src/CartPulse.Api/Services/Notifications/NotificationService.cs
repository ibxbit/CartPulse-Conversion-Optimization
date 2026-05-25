using CartPulse.Api.Data;
using CartPulse.Api.Models;
using CartPulse.Api.Util;
using CartPulse.Shared.Dtos.Notifications;
using CartPulse.Shared.Enums;
using Microsoft.EntityFrameworkCore;

namespace CartPulse.Api.Services.Notifications;

public interface INotificationService
{
    public const int UnreadCap = 100;
    public const int DefaultListLimit = 100;

    /// <summary>
    /// Returns notifications visible to <paramref name="currentUserId"/>:
    /// directed (TargetUserId == currentUserId) and broadcast (TargetUserId == null).
    /// Read state for broadcasts is per-user (NotificationReads); read state for
    /// directed notifications is the row's Read flag.
    /// </summary>
    Task<NotificationListResponse> ListAsync(
        Guid currentUserId,
        bool unreadOnly,
        int? take,
        CancellationToken ct);

    /// <summary>Per-user unread count (capped at <see cref="UnreadCap"/>).</summary>
    Task<int> GetUnreadCountAsync(Guid currentUserId, CancellationToken ct);

    /// <summary>
    /// Creates a notification. <paramref name="targetUserId"/> = null is a broadcast.
    /// Per-user unread cap is enforced inside <see cref="ListAsync"/> / <see cref="GetUnreadCountAsync"/>;
    /// global retention here only trims persisted broadcast history when it grows unbounded.
    /// </summary>
    Task<Notification> CreateAsync(
        string title,
        string body,
        AlertSeverity severity,
        string? category,
        Guid? targetUserId,
        CancellationToken ct);

    /// <summary>
    /// Marks a single notification as read for <paramref name="currentUserId"/>.
    /// Returns Updated=0 when the notification is not visible to that user
    /// (e.g., directed at someone else, or does not exist) — never leaks existence.
    /// </summary>
    Task<MarkReadResponse> MarkReadAsync(Guid id, Guid currentUserId, CancellationToken ct);

    /// <summary>Marks every notification visible to <paramref name="currentUserId"/> as read.</summary>
    Task<MarkReadResponse> MarkAllReadAsync(Guid currentUserId, CancellationToken ct);
}

public sealed class NotificationService : INotificationService
{
    private readonly AppDbContext _db;
    private readonly ITimeFormatter _time;

    public NotificationService(AppDbContext db, ITimeFormatter time)
    {
        _db = db;
        _time = time;
    }

    public async Task<NotificationListResponse> ListAsync(
        Guid currentUserId,
        bool unreadOnly,
        int? take,
        CancellationToken ct)
    {
        var capped = Math.Clamp(take ?? INotificationService.DefaultListLimit, 1, INotificationService.UnreadCap);
        var rows = await BuildVisibleQuery(currentUserId, unreadOnly)
            .OrderByDescending(x => x.CreatedAtUtc)
            .Take(capped)
            .ToListAsync(ct);
        var unreadCount = await GetUnreadCountAsync(currentUserId, ct);

        return new NotificationListResponse
        {
            UnreadCount = unreadCount,
            UnreadCap = INotificationService.UnreadCap,
            TotalReturned = rows.Count,
            Items = rows.Select(Map).ToList()
        };
    }

    public async Task<int> GetUnreadCountAsync(Guid currentUserId, CancellationToken ct)
    {
        var count = await BuildVisibleQuery(currentUserId, unreadOnly: true).CountAsync(ct);
        return Math.Min(count, INotificationService.UnreadCap);
    }

    public async Task<Notification> CreateAsync(
        string title,
        string body,
        AlertSeverity severity,
        string? category,
        Guid? targetUserId,
        CancellationToken ct)
    {
        var notification = new Notification
        {
            Title = title,
            Body = body,
            Severity = severity,
            Read = false,
            CreatedAtUtc = DateTime.UtcNow,
            Category = category,
            TargetUserId = targetUserId
        };
        _db.Notifications.Add(notification);
        await _db.SaveChangesAsync(ct);
        return notification;
    }

    public async Task<MarkReadResponse> MarkReadAsync(Guid id, Guid currentUserId, CancellationToken ct)
    {
        var notification = await _db.Notifications.FirstOrDefaultAsync(n => n.Id == id, ct);
        var updated = 0;
        if (notification is not null && IsVisibleTo(notification, currentUserId))
        {
            if (notification.TargetUserId == currentUserId)
            {
                if (!notification.Read)
                {
                    notification.Read = true;
                    notification.ReadAtUtc = DateTime.UtcNow;
                    updated = 1;
                }
            }
            else
            {
                // Broadcast → record per-user read receipt (idempotent).
                var existing = await _db.NotificationReads
                    .FirstOrDefaultAsync(r => r.NotificationId == id && r.UserId == currentUserId, ct);
                if (existing is null)
                {
                    _db.NotificationReads.Add(new NotificationRead
                    {
                        NotificationId = id,
                        UserId = currentUserId,
                        ReadAtUtc = DateTime.UtcNow
                    });
                    updated = 1;
                }
            }
            if (updated > 0)
            {
                await _db.SaveChangesAsync(ct);
            }
        }
        var remaining = await GetUnreadCountAsync(currentUserId, ct);
        return new MarkReadResponse { Updated = updated, RemainingUnread = remaining };
    }

    public async Task<MarkReadResponse> MarkAllReadAsync(Guid currentUserId, CancellationToken ct)
    {
        var nowUtc = DateTime.UtcNow;
        var updated = 0;

        // 1) Directed unread → flip Read flag.
        var directed = await _db.Notifications
            .Where(n => n.TargetUserId == currentUserId && !n.Read)
            .ToListAsync(ct);
        foreach (var n in directed)
        {
            n.Read = true;
            n.ReadAtUtc = nowUtc;
            updated++;
        }

        // 2) Broadcast unread → insert per-user receipts that don't already exist.
        var alreadyReadBroadcastIds = await _db.NotificationReads
            .Where(r => r.UserId == currentUserId)
            .Select(r => r.NotificationId)
            .ToListAsync(ct);
        var unreadBroadcastIds = await _db.Notifications
            .Where(n => n.TargetUserId == null && !alreadyReadBroadcastIds.Contains(n.Id))
            .Select(n => n.Id)
            .ToListAsync(ct);
        foreach (var nid in unreadBroadcastIds)
        {
            _db.NotificationReads.Add(new NotificationRead
            {
                NotificationId = nid,
                UserId = currentUserId,
                ReadAtUtc = nowUtc
            });
            updated++;
        }

        if (updated > 0)
        {
            await _db.SaveChangesAsync(ct);
        }
        return new MarkReadResponse { Updated = updated, RemainingUnread = 0 };
    }

    private static bool IsVisibleTo(Notification n, Guid currentUserId)
        => n.TargetUserId == null || n.TargetUserId == currentUserId;

    /// <summary>
    /// Projects every notification visible to the current user with a per-user
    /// "isRead" boolean, then optionally filters down to unread.
    /// Filtering on the server: prevents cross-user data leakage at the query layer.
    /// </summary>
    private IQueryable<NotificationView> BuildVisibleQuery(Guid currentUserId, bool unreadOnly)
    {
        var readIds = _db.NotificationReads
            .Where(r => r.UserId == currentUserId)
            .Select(r => r.NotificationId);

        var query =
            from n in _db.Notifications.AsNoTracking()
            where n.TargetUserId == null || n.TargetUserId == currentUserId
            let isRead = (n.TargetUserId == currentUserId && n.Read)
                         || (n.TargetUserId == null && readIds.Contains(n.Id))
            select new NotificationView
            {
                Id = n.Id,
                Title = n.Title,
                Body = n.Body,
                Severity = n.Severity,
                CreatedAtUtc = n.CreatedAtUtc,
                ReadAtUtc = n.TargetUserId == currentUserId ? n.ReadAtUtc : (DateTime?)null,
                Category = n.Category,
                IsRead = isRead
            };

        if (unreadOnly)
        {
            query = query.Where(x => !x.IsRead);
        }
        return query;
    }

    private NotificationResponse Map(NotificationView n) => new()
    {
        Id = n.Id,
        Title = n.Title,
        Body = n.Body,
        Severity = n.Severity,
        Read = n.IsRead,
        CreatedAtUtc = n.CreatedAtUtc,
        CreatedAtDisplay12h = _time.FormatDateAnd12Hour(n.CreatedAtUtc),
        CreatedAtServerLocal = _time.FormatDateAnd12Hour(n.CreatedAtUtc),
        ReadAtUtc = n.ReadAtUtc,
        Category = n.Category
    };

    private sealed class NotificationView
    {
        public Guid Id { get; set; }
        public string Title { get; set; } = string.Empty;
        public string Body { get; set; } = string.Empty;
        public AlertSeverity Severity { get; set; }
        public DateTime CreatedAtUtc { get; set; }
        public DateTime? ReadAtUtc { get; set; }
        public string? Category { get; set; }
        public bool IsRead { get; set; }
    }
}
