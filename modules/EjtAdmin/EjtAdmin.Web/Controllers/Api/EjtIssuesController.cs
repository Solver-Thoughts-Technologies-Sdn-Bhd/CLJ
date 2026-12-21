using EjtAdmin.Application.Common.Interfaces;
using EjtAdmin.Application.Features.EjtIssues;
using EjtAdmin.Application.Features.EjtIssues.Commands;
using EjtAdmin.Application.Features.EjtIssues.Queries;
using EjtAdmin.Domain.Enums;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace EjtAdmin.Web.Controllers.Api;

[Microsoft.AspNetCore.Authorization.Authorize]
[TypeFilter(typeof(EjtAccess))]
[ApiController]
[Route("api/v1/ejt")]
public class EjtIssuesController : ControllerBase
{
    private readonly IMediator _mediator;
    private readonly EjtAdmin.Infrastructure.Storage.PgEjtIssueStore _store;

    public EjtIssuesController(IMediator mediator, EjtAdmin.Infrastructure.Storage.PgEjtIssueStore store)
    {
        _mediator = mediator;
        _store = store;
    }

    [HttpGet("dashboard-summary")]
    public async Task<IActionResult> GetDashboardSummary(CancellationToken ct) =>
        Ok(await _mediator.Send(new GetEjtDashboardSummaryQuery(), ct));

    [HttpGet("templates")]
    public async Task<IActionResult> GetTemplates(CancellationToken ct) =>
        Ok(await _mediator.Send(new GetEjtTemplatesQuery(), ct));

    [HttpGet("issues")]
    public async Task<IActionResult> Search(
        [FromQuery] string? q = null,
        [FromQuery] string? status = null,
        [FromQuery] int? year = null,
        CancellationToken ct = default)
    {
        EjtStatus? parsedStatus = null;
        if (!string.IsNullOrWhiteSpace(status) && Enum.TryParse<EjtStatus>(status, true, out var st))
            parsedStatus = st;
        return Ok(await _mediator.Send(new SearchEjtIssuesQuery(parsedStatus, q, year), ct));
    }

    [HttpGet("issues/{id:int}")]
    public async Task<IActionResult> GetById(int id, CancellationToken ct)
    {
        var dto = await _mediator.Send(new GetEjtIssueByIdQuery(id), ct);
        return dto is null ? NotFound(new { errors = new[] { "Issue not found." } }) : Ok(dto);
    }

    [HttpPost("issues")]
    public async Task<IActionResult> Create([FromBody] CreateEjtRequest request, CancellationToken ct)
    {
        var userName = User.Identity?.Name ?? "User";
        var res = await _mediator.Send(new CreateEjtIssueCommand(request, userName), ct);
        return res.Succeeded
            ? Ok(res.Value)
            : BadRequest(new { errors = res.Errors });
    }

    [HttpPost("issues/{id:int}/extract")]
    [RequestSizeLimit(50_000_000)]
    public async Task<IActionResult> ExtractPdf(int id, IFormFile file, CancellationToken ct)
    {
        if (file is null || file.Length == 0)
            return BadRequest(new { errors = new[] { "Please choose a PDF file to upload." } });
        if (!file.FileName.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
            return BadRequest(new { errors = new[] { "Only .pdf files are supported." } });

        using var ms = new MemoryStream();
        await file.CopyToAsync(ms, ct);
        var res = await _mediator.Send(new ExtractEjtPdfCommand(id, ms.ToArray(), file.FileName), ct);
        return res.Succeeded
            ? Ok(res.Value)
            : BadRequest(new { errors = res.Errors });
    }

    [HttpPost("preview")]
    public IActionResult Preview([FromBody] ExtractedEjtData data, [FromServices] IEjtHtmlSanitizer sanitizer) =>
        Ok(new
        {
            sanitizedSubject = sanitizer.Sanitize(data.Subject),
            sanitizedHeadnotes = sanitizer.Sanitize(data.Headnotes),
            sanitizedJudgmentHtml = sanitizer.Sanitize(data.JudgmentHtml)
        });

    [HttpPut("issues/{id:int}")]
    public async Task<IActionResult> SaveContent(int id, [FromBody] ExtractedEjtData data, CancellationToken ct)
    {
        var res = await _mediator.Send(new SaveEjtContentCommand(id, data), ct);
        return res.Succeeded
            ? Ok(res.Value)
            : BadRequest(new { errors = res.Errors });
    }

    [HttpPost("issues/{id:int}/submit")]
    public async Task<IActionResult> SubmitForReview(int id, CancellationToken ct)
    {
        var res = await _mediator.Send(new SubmitEjtForReviewCommand(id), ct);
        return res.Succeeded
            ? Ok(res.Value)
            : BadRequest(new { errors = res.Errors });
    }

    public record RequestChangesBody(string? Comment);

    [HttpPost("issues/{id:int}/request-changes")]
    public async Task<IActionResult> RequestChanges(int id, [FromBody] RequestChangesBody? body, CancellationToken ct)
    {
        var res = await _mediator.Send(new RequestEjtChangesCommand(id, body?.Comment), ct);
        return res.Succeeded
            ? Ok(res.Value)
            : BadRequest(new { errors = res.Errors });
    }

    [HttpPost("issues/{id:int}/approve")]
    public async Task<IActionResult> Approve(int id, CancellationToken ct)
    {
        var res = await _mediator.Send(new ApproveEjtIssueCommand(id), ct);
        return res.Succeeded
            ? Ok(res.Value)
            : BadRequest(new { errors = res.Errors });
    }

    [HttpDelete("issues/{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        var res = await _mediator.Send(new DeleteEjtIssueCommand(id), ct);
        return res.Succeeded ? Ok(new { success = true }) : NotFound(new { errors = res.Errors });
    }

    [HttpGet("issues/{id:int}/pdf")]
    public async Task<IActionResult> DownloadPdf(int id)
    {
        var issue = await _store.PdfAsync(id);
        if (issue == null) return NotFound();
        return File(issue.Value.Data, "application/pdf", issue.Value.Name);
    }
}
