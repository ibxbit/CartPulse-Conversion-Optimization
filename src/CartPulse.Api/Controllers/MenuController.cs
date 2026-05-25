using CartPulse.Api.Services.Auth;
using CartPulse.Shared.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CartPulse.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public sealed class MenuController : ControllerBase
{
    private readonly IMenuPermissionService _menu;

    public MenuController(IMenuPermissionService menu)
    {
        _menu = menu;
    }

    [HttpGet]
    public ActionResult<MenuResponse> Get()
    {
        var roleClaim = User.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value;
        if (string.IsNullOrEmpty(roleClaim) || !Enum.TryParse<UserRole>(roleClaim, out var role))
        {
            return Forbid();
        }
        return Ok(_menu.GetMenuFor(role));
    }
}
