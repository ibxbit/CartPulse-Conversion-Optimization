using CartPulse.Api.Services.Notifications;
using CartPulse.Api.Util;
using CartPulse.Shared.Enums;
using CartPulse.Tests.TestHelpers;
using Xunit;

namespace CartPulse.Tests.Services.Notifications;

/// <summary>
/// Notification service unit tests focused on per-user data isolation.
/// Each test uses a fresh in-memory SQLite DB and never touches the API surface.
/// </summary>
public class NotificationServiceTests
{
    private static readonly Guid Alice = Guid.Parse("00000000-0000-0000-0000-0000000000a1");
    private static readonly Guid Bob = Guid.Parse("00000000-0000-0000-0000-0000000000b2");

    private static NotificationService NewService(DbFactory f, Microsoft.EntityFrameworkCore.DbContext? _ = null)
        => new(f.CreateContext(), new TimeFormatter(TestConfig.Build()));

    [Fact]
    public async Task UnreadCap_IsEnforcedPerUser()
    {
        using var f = new DbFactory();
        var svc = NewService(f);

        for (int i = 0; i < INotificationService.UnreadCap + 5; i++)
        {
            await svc.CreateAsync($"alice-{i}", "body", AlertSeverity.Info, "test", Alice, default);
        }

        var unread = await svc.GetUnreadCountAsync(Alice, default);
        Assert.Equal(INotificationService.UnreadCap, unread);

        // Bob has none of his own.
        var bobUnread = await svc.GetUnreadCountAsync(Bob, default);
        Assert.Equal(0, bobUnread);
    }

    [Fact]
    public async Task DirectedNotifications_AreInvisibleToOtherUsers()
    {
        using var f = new DbFactory();
        var svc = NewService(f);

        await svc.CreateAsync("for-alice-1", "body", AlertSeverity.Info, null, Alice, default);
        await svc.CreateAsync("for-alice-2", "body", AlertSeverity.Info, null, Alice, default);
        await svc.CreateAsync("for-bob-1", "body", AlertSeverity.Info, null, Bob, default);

        var aliceList = await svc.ListAsync(Alice, unreadOnly: true, take: 100, default);
        var bobList = await svc.ListAsync(Bob, unreadOnly: true, take: 100, default);

        Assert.Equal(2, aliceList.Items.Count);
        Assert.All(aliceList.Items, n => Assert.StartsWith("for-alice", n.Title));
        Assert.Single(bobList.Items);
        Assert.StartsWith("for-bob", bobList.Items[0].Title);
    }

    [Fact]
    public async Task BroadcastNotifications_AreVisibleToEveryUser_ButReadStateIsPerUser()
    {
        using var f = new DbFactory();
        var svc = NewService(f);

        var broadcast = await svc.CreateAsync("global", "body", AlertSeverity.Warning, null, targetUserId: null, default);

        // Both users see it as unread initially.
        Assert.Equal(1, await svc.GetUnreadCountAsync(Alice, default));
        Assert.Equal(1, await svc.GetUnreadCountAsync(Bob, default));

        // Alice marks it read; Bob is unaffected.
        var marked = await svc.MarkReadAsync(broadcast.Id, Alice, default);
        Assert.Equal(1, marked.Updated);

        Assert.Equal(0, await svc.GetUnreadCountAsync(Alice, default));
        Assert.Equal(1, await svc.GetUnreadCountAsync(Bob, default));

        // The list call also reflects per-user read state.
        var aliceItems = await svc.ListAsync(Alice, unreadOnly: false, take: 50, default);
        var bobItems = await svc.ListAsync(Bob, unreadOnly: false, take: 50, default);
        Assert.True(aliceItems.Items.Single().Read);
        Assert.False(bobItems.Items.Single().Read);
    }

    [Fact]
    public async Task MarkReadAsync_WithCrossUserId_DoesNotChangeOtherUsersState()
    {
        using var f = new DbFactory();
        var svc = NewService(f);

        var aliceNotif = await svc.CreateAsync("alice-only", "body", AlertSeverity.Info, null, Alice, default);

        // Bob attempts to mark Alice's notification read.
        var crossAttempt = await svc.MarkReadAsync(aliceNotif.Id, Bob, default);
        Assert.Equal(0, crossAttempt.Updated);

        // Alice's notification is still unread.
        Assert.Equal(1, await svc.GetUnreadCountAsync(Alice, default));
        Assert.Equal(0, await svc.GetUnreadCountAsync(Bob, default));
    }

    [Fact]
    public async Task MarkReadAsync_WithUnknownId_ReturnsZeroAndDoesNotLeakExistence()
    {
        using var f = new DbFactory();
        var svc = NewService(f);

        var result = await svc.MarkReadAsync(Guid.NewGuid(), Alice, default);
        Assert.Equal(0, result.Updated);
        Assert.Equal(0, result.RemainingUnread);
    }

    [Fact]
    public async Task MarkAllReadAsync_DrainsOnlyCurrentUser()
    {
        using var f = new DbFactory();
        var svc = NewService(f);

        await svc.CreateAsync("a1", "b", AlertSeverity.Info, null, Alice, default);
        await svc.CreateAsync("a2", "b", AlertSeverity.Info, null, Alice, default);
        await svc.CreateAsync("b1", "b", AlertSeverity.Info, null, Bob, default);
        await svc.CreateAsync("broadcast", "b", AlertSeverity.Info, null, null, default);

        // Alice marks all read — her two directed + the one broadcast = 3 updated.
        var aliceResult = await svc.MarkAllReadAsync(Alice, default);
        Assert.Equal(3, aliceResult.Updated);
        Assert.Equal(0, aliceResult.RemainingUnread);

        // Bob still sees his directed + the broadcast = 2 unread.
        Assert.Equal(2, await svc.GetUnreadCountAsync(Bob, default));
    }

    [Fact]
    public async Task ListAsync_HonoursUnreadOnlyToggle_PerUser()
    {
        using var f = new DbFactory();
        var svc = NewService(f);

        await svc.CreateAsync("u", "b", AlertSeverity.Info, null, Alice, default);
        var first = await svc.ListAsync(Alice, unreadOnly: true, take: 50, default);
        Assert.Single(first.Items);

        await svc.MarkAllReadAsync(Alice, default);

        var afterRead = await svc.ListAsync(Alice, unreadOnly: true, take: 50, default);
        Assert.Empty(afterRead.Items);

        var allHistory = await svc.ListAsync(Alice, unreadOnly: false, take: 50, default);
        Assert.Single(allHistory.Items);
        Assert.True(allHistory.Items[0].Read);
    }

    [Fact]
    public async Task BroadcastReadReceipt_IsIdempotent()
    {
        using var f = new DbFactory();
        var svc = NewService(f);

        var broadcast = await svc.CreateAsync("bc", "b", AlertSeverity.Info, null, null, default);
        var first = await svc.MarkReadAsync(broadcast.Id, Alice, default);
        var second = await svc.MarkReadAsync(broadcast.Id, Alice, default);

        Assert.Equal(1, first.Updated);
        Assert.Equal(0, second.Updated); // already read — no row inserted, no error.
        Assert.Equal(0, await svc.GetUnreadCountAsync(Alice, default));
    }
}
