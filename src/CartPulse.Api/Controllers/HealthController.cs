using Microsoft.AspNetCore.Mvc;

namespace CartPulse.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public sealed class HealthController : ControllerBase
{
    [HttpGet]
    public IActionResult Get()
    {
        return Ok(new
        {
            service = "CartPulse.Api",
            status = "ok",
            timestampUtc = DateTime.UtcNow.ToString("o")
        });
    }
}
