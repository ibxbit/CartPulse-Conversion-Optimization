using CartPulse.Api.Security;
using CartPulse.Api.Services.Notifications;
using CartPulse.Shared.Dtos.Notifications;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CartPulse.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public sealed class NotificationsController : ControllerBase
{
    private readonly INotificationService _service;
    private readonly ICurrentUserAccessor _currentUser;

    public NotificationsController(INotificationService service, ICurrentUserAccessor currentUser)
    {
        _service = service;
        _currentUser = currentUser;
    }

    [HttpGet]
    public async Task<ActionResult<NotificationListResponse>> List(
        [FromQuery] bool unreadOnly = true,
        [FromQuery] int? take = null,
        CancellationToken ct = default)
    {
        var user = _currentUser.Require();
        return Ok(await _service.ListAsync(user.UserId, unreadOnly, take, ct));
    }

    [HttpGet("unread-count")]
    public async Task<ActionResult<object>> UnreadCount(CancellationToken ct)
    {
        var user = _currentUser.Require();
        var count = await _service.GetUnreadCountAsync(user.UserId, ct);
        return Ok(new { unreadCount = count, unreadCap = INotificationService.UnreadCap });
    }

    [HttpPost("{id:guid}/read")]
    public async Task<ActionResult<MarkReadResponse>> MarkRead(Guid id, CancellationToken ct)
    {
        var user = _currentUser.Require();
        var result = await _service.MarkReadAsync(id, user.UserId, ct);
        return Ok(result);
    }

    [HttpPost("read-all")]
    public async Task<ActionResult<MarkReadResponse>> MarkAllRead(CancellationToken ct)
    {
        var user = _currentUser.Require();
        var result = await _service.MarkAllReadAsync(user.UserId, ct);
        return Ok(result);
    }
}
