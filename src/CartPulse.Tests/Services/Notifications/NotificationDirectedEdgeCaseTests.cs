using CartPulse.Api.Services.Notifications;
using CartPulse.Api.Util;
using CartPulse.Shared.Enums;
using CartPulse.Tests.TestHelpers;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace CartPulse.Tests.Services.Notifications;

/// <summary>
/// Edge cases for directed-notification ownership: mutation and read attempts
/// across users must never alter another user's data, and must never reveal
/// the existence of another user's notifications. These complement the
/// happy-path tests in <see cref="NotificationServiceTests"/>.
/// </summary>
public class NotificationDirectedEdgeCaseTests
{
    private static readonly Guid Alice = Guid.Parse("00000000-0000-0000-0000-0000000000a1");
    private static readonly Guid Bob = Guid.Parse("00000000-0000-0000-0000-0000000000b2");
    private static readonly Guid Carol = Guid.Parse("00000000-0000-0000-0000-0000000000c3");

    private static NotificationService NewService(DbFactory f, out CartPulse.Api.Data.AppDbContext ctx)
    {
        ctx = f.CreateContext();
        return new NotificationService(ctx, new TimeFormatter(TestConfig.Build()));
    }

    [Fact]
    public async Task ListAsync_DoesNotReturnDirectedNotificationsTargetedAtOtherUsers()
    {
        using var f = new DbFactory();
        var svc = NewService(f, out var ctx);
        await using var _ = ctx;

        await svc.CreateAsync("alice-only", "b", AlertSeverity.Info, null, Alice, default);
        await svc.CreateAsync("bob-only", "b", AlertSeverity.Info, null, Bob, default);
        await svc.CreateAsync("carol-only", "b", AlertSeverity.Info, null, Carol, default);

        var aliceUnread = await svc.ListAsync(Alice, unreadOnly: true, take: 100, default);
        Assert.Single(aliceUnread.Items);
        Assert.Equal("alice-only", aliceUnread.Items[0].Title);

        var aliceAll = await svc.ListAsync(Alice, unreadOnly: false, take: 100, default);
        Assert.Single(aliceAll.Items);
        Assert.DoesNotContain(aliceAll.Items, n => n.Title is "bob-only" or "carol-only");
    }

    [Fact]
    public async Task MarkReadAsync_OnAnotherUsersDirectedNotification_LeavesPersistedReadFlagUnchanged()
    {
        using var f = new DbFactory();
        var svc = NewService(f, out var ctx);
        await using var _ = ctx;

        var bobsNotif = await svc.CreateAsync("bob-confidential", "b", AlertSeverity.Critical, null, Bob, default);
        Assert.False(bobsNotif.Read);

        // Alice attempts to mark Bob's notification read.
        var attempt = await svc.MarkReadAsync(bobsNotif.Id, Alice, default);
        Assert.Equal(0, attempt.Updated);

        // Reload from a fresh context to confirm nothing was persisted.
        await using var verify = f.CreateContext();
        var reloaded = await verify.Notifications.SingleAsync(n => n.Id == bobsNotif.Id);
        Assert.False(reloaded.Read);
        Assert.Null(reloaded.ReadAtUtc);

        // No spurious read receipt should have been planted for Alice either.
        var aliceReceipts = await verify.NotificationReads
            .Where(r => r.UserId == Alice).CountAsync();
        Assert.Equal(0, aliceReceipts);
    }

    [Fact]
    public async Task MarkAllReadAsync_DoesNotInsertReceiptsForOtherUsersDirectedNotifications()
    {
        using var f = new DbFactory();
        var svc = NewService(f, out var ctx);
        await using var _ = ctx;

        await svc.CreateAsync("alice-1", "b", AlertSeverity.Info, null, Alice, default);
        await svc.CreateAsync("alice-2", "b", AlertSeverity.Info, null, Alice, default);
        await svc.CreateAsync("bob-1", "b", AlertSeverity.Info, null, Bob, default);
        await svc.CreateAsync("broadcast", "b", AlertSeverity.Warning, null, null, default);

        var result = await svc.MarkAllReadAsync(Alice, default);
        // 2 directed (Alice's) + 1 broadcast receipt = 3 updates.
        Assert.Equal(3, result.Updated);

        await using var verify = f.CreateContext();

        // Bob's directed notification untouched.
        var bobsNotif = await verify.Notifications.SingleAsync(n => n.Title == "bob-1");
        Assert.False(bobsNotif.Read);

        // Alice has only ONE NotificationRead row — for the broadcast.
        // Crucially, no receipt was inserted against bob-1 (which would be an unauth scope leak).
        var aliceReceipts = await verify.NotificationReads
            .Where(r => r.UserId == Alice)
            .Select(r => r.NotificationId)
            .ToListAsync();
        Assert.Single(aliceReceipts);
        Assert.NotEqual(bobsNotif.Id, aliceReceipts[0]);
    }

    [Fact]
    public async Task GetUnreadCountAsync_NeverCountsAnotherUsersDirectedNotifications()
    {
        using var f = new DbFactory();
        var svc = NewService(f, out var ctx);
        await using var _ = ctx;

        // 5 directed at Bob.
        for (var i = 0; i < 5; i++)
            await svc.CreateAsync($"bob-{i}", "b", AlertSeverity.Info, null, Bob, default);
        // 2 directed at Alice.
        for (var i = 0; i < 2; i++)
            await svc.CreateAsync($"alice-{i}", "b", AlertSeverity.Info, null, Alice, default);
        // 1 broadcast.
        await svc.CreateAsync("bc", "b", AlertSeverity.Info, null, null, default);

        Assert.Equal(3, await svc.GetUnreadCountAsync(Alice, default));   // 2 directed + 1 broadcast
        Assert.Equal(6, await svc.GetUnreadCountAsync(Bob, default));     // 5 directed + 1 broadcast
        Assert.Equal(1, await svc.GetUnreadCountAsync(Carol, default));   // just the broadcast
    }

    [Fact]
    public async Task BroadcastReadReceiptForUserA_DoesNotAffectUserBsView()
    {
        using var f = new DbFactory();
        var svc = NewService(f, out var ctx);
        await using var _ = ctx;

        var bc = await svc.CreateAsync("global", "b", AlertSeverity.Info, null, null, default);

        await svc.MarkReadAsync(bc.Id, Alice, default);

        // The shared notification row never flipped its persisted Read flag —
        // that flag belongs to the directed semantics only.
        await using var verify = f.CreateContext();
        var reloaded = await verify.Notifications.SingleAsync(n => n.Id == bc.Id);
        Assert.False(reloaded.Read);

        // Alice has a receipt; Bob does not.
        Assert.True(await verify.NotificationReads.AnyAsync(r => r.NotificationId == bc.Id && r.UserId == Alice));
        Assert.False(await verify.NotificationReads.AnyAsync(r => r.NotificationId == bc.Id && r.UserId == Bob));

        // Per-user List reflects this without leakage either way.
        var aliceList = await svc.ListAsync(Alice, unreadOnly: false, take: 100, default);
        var bobList = await svc.ListAsync(Bob, unreadOnly: false, take: 100, default);
        Assert.True(aliceList.Items.Single(n => n.Id == bc.Id).Read);
        Assert.False(bobList.Items.Single(n => n.Id == bc.Id).Read);
    }

    [Fact]
    public async Task UnreadCap_AppliesPerUser_NotGlobally()
    {
        using var f = new DbFactory();
        var svc = NewService(f, out var ctx);
        await using var _ = ctx;

        // Fill Alice's bell to the cap with directed notifications.
        for (var i = 0; i < INotificationService.UnreadCap; i++)
            await svc.CreateAsync($"alice-{i}", "b", AlertSeverity.Info, null, Alice, default);
        // Fill Bob's separately.
        for (var i = 0; i < INotificationService.UnreadCap; i++)
            await svc.CreateAsync($"bob-{i}", "b", AlertSeverity.Info, null, Bob, default);

        // Both at the per-user cap; one user's count must NOT bleed into the other's.
        Assert.Equal(INotificationService.UnreadCap, await svc.GetUnreadCountAsync(Alice, default));
        Assert.Equal(INotificationService.UnreadCap, await svc.GetUnreadCountAsync(Bob, default));
        Assert.Equal(0, await svc.GetUnreadCountAsync(Carol, default));
    }
}
