using CartPulse.Api.Authorization;
using CartPulse.Api.Services.Users;
using CartPulse.Shared.Dtos.Users;
using CartPulse.Shared.Enums;
using Microsoft.AspNetCore.Mvc;

namespace CartPulse.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[RequireRole(UserRole.Admin)]
public sealed class UsersController : ControllerBase
{
    private readonly IUserService _users;

    public UsersController(IUserService users)
    {
        _users = users;
    }

    [HttpGet]
    public async Task<ActionResult<List<UserResponse>>> List(CancellationToken ct)
    {
        return Ok(await _users.ListAsync(ct));
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateUserRequest request, CancellationToken ct)
    {
        if (!ModelState.IsValid) return BadRequest(ModelState);

        var result = await _users.CreateAsync(request, ct);
        return ToHttp(result, onSuccess: u => CreatedAtAction(nameof(List), new { id = u.Id }, u));
    }

    [HttpPut("{id:guid}/role")]
    public async Task<IActionResult> UpdateRole(Guid id, [FromBody] UpdateRoleRequest request, CancellationToken ct)
    {
        if (!ModelState.IsValid) return BadRequest(ModelState);

        var result = await _users.UpdateRoleAsync(id, request.Role, ct);
        return ToHttp(result);
    }

    [HttpPut("{id:guid}/password")]
    public async Task<IActionResult> ResetPassword(Guid id, [FromBody] ResetPasswordRequest request, CancellationToken ct)
    {
        if (!ModelState.IsValid) return BadRequest(ModelState);

        var result = await _users.ResetPasswordAsync(id, request.NewPassword, ct);
        return ToHttp(result);
    }

    [HttpPost("{id:guid}/deactivate")]
    public async Task<IActionResult> Deactivate(Guid id, CancellationToken ct)
    {
        var result = await _users.DeactivateAsync(id, ct);
        return ToHttp(result);
    }

    private IActionResult ToHttp(
        UserOperationResult result,
        Func<UserResponse, IActionResult>? onSuccess = null)
    {
        return result.Status switch
        {
            UserOperationStatus.Success => onSuccess is not null && result.User is not null
                ? onSuccess(result.User)
                : Ok(result.User),
            UserOperationStatus.NotFound => NotFound(new { error = result.ErrorCode, message = result.Message }),
            UserOperationStatus.Conflict => Conflict(new { error = result.ErrorCode, message = result.Message }),
            UserOperationStatus.Forbidden => StatusCode(StatusCodes.Status403Forbidden,
                new { error = result.ErrorCode, message = result.Message }),
            UserOperationStatus.Validation => BadRequest(new { error = result.ErrorCode, message = result.Message }),
            _ => StatusCode(StatusCodes.Status500InternalServerError)
        };
    }
}
