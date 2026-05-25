using CartPulse.Api.Security;
using CartPulse.Api.Services.Reporting;
using CartPulse.Shared.Dtos.Reports;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CartPulse.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public sealed class ReportsController : ControllerBase
{
    private readonly IReportExportService _service;
    private readonly ICurrentUserAccessor _currentUser;

    public ReportsController(IReportExportService service, ICurrentUserAccessor currentUser)
    {
        _service = service;
        _currentUser = currentUser;
    }

    [HttpPost("export")]
    public async Task<ActionResult<ReportExportResponse>> Export(
        [FromBody] ReportExportRequest request,
        CancellationToken ct)
    {
        if (!ModelState.IsValid) return BadRequest(ModelState);

        var owner = _currentUser.Require();
        var outcome = await _service.ExportAsync(request, owner, ct);
        return outcome.Status switch
        {
            ReportExportStatus.Success => Ok(outcome.Payload),
            ReportExportStatus.Validation => BadRequest(new { error = outcome.ErrorCode, message = outcome.Message }),
            ReportExportStatus.Failure => StatusCode(StatusCodes.Status500InternalServerError,
                new { error = outcome.ErrorCode, message = outcome.Message }),
            _ => StatusCode(StatusCodes.Status500InternalServerError)
        };
    }

    [HttpGet("download/{reportId:guid}")]
    public async Task<IActionResult> Download(Guid reportId, CancellationToken ct)
    {
        var requester = _currentUser.Require();
        var result = await _service.ResolveDownloadAsync(reportId, requester, ct);
        return result.Status switch
        {
            // 404 hides the existence of reports owned by other users (no enumeration leak).
            ReportDownloadStatus.NotFound => NotFound(new { error = "report_not_found" }),
            // 403 only after a row was found AND the requester is neither owner nor admin.
            ReportDownloadStatus.Forbidden => StatusCode(
                StatusCodes.Status403Forbidden,
                new { error = "report_forbidden", message = "Only the report owner or an Admin may download." }),
            ReportDownloadStatus.Authorized => StreamAuthorizedFile(result),
            _ => StatusCode(StatusCodes.Status500InternalServerError)
        };
    }

    private FileStreamResult StreamAuthorizedFile(ReportDownloadResult result)
    {
        var stream = new FileStream(result.FilePath!, FileMode.Open, FileAccess.Read, FileShare.Read);
        return File(stream, "application/pdf", result.FileName);
    }
}
