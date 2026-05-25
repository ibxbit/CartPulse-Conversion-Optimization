using CartPulse.Api.Authorization;
using CartPulse.Api.Services.Csv;
using CartPulse.Api.Services.Sessions;
using CartPulse.Shared.Dtos.Products;
using CartPulse.Shared.Dtos.Sessions;
using CartPulse.Shared.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CartPulse.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public sealed class SessionsController : ControllerBase
{
    private readonly ISessionService _sessions;
    private readonly ISessionCsvImporter _importer;

    public SessionsController(ISessionService sessions, ISessionCsvImporter importer)
    {
        _sessions = sessions;
        _importer = importer;
    }

    [HttpGet]
    public async Task<ActionResult<List<SessionListItem>>> List(
        [FromQuery] string? visitorId,
        [FromQuery] DateTime? from,
        [FromQuery] DateTime? to,
        [FromQuery] int? take,
        [FromQuery] int? skip,
        CancellationToken ct)
    {
        return Ok(await _sessions.ListAsync(visitorId, from, to, take, skip, ct));
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<SessionResponse>> Get(Guid id, CancellationToken ct)
    {
        var session = await _sessions.GetAsync(id, ct);
        if (session is null) return NotFound(new { error = "session_not_found" });
        return Ok(session);
    }

    [HttpPost("import")]
    [RequireRole(UserRole.Admin)]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(16 * 1024 * 1024)]
    public async Task<ActionResult<ImportResult>> Import(IFormFile file, CancellationToken ct)
    {
        if (file is null || file.Length == 0)
        {
            return BadRequest(new { error = "file_required", message = "Upload a CSV file under 'file' form field." });
        }

        await using var stream = file.OpenReadStream();
        var result = await _importer.ImportAsync(stream, ct);
        return Ok(result);
    }
}
