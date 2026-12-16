using System;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using XMLAutoTagger.Application.Common.Interfaces;
using XMLAutoTagger.Application.Features.LegislationRecords;
using XMLAutoTagger.Application.Features.LegislationRecords.Commands;
using XMLAutoTagger.Application.Features.LegislationRecords.Queries;

namespace XMLAutoTagger.WebAPI.Controllers.Api
{
    [ApiController]
    [Route("api/legislation-records")]
    public class LegislationRecordsController : ControllerBase
    {
        private readonly IMediator _mediator;
        private readonly ICurrentUserService _currentUser;

        public LegislationRecordsController(IMediator mediator, ICurrentUserService currentUser)
        {
            _mediator = mediator;
            _currentUser = currentUser;
        }

        [HttpGet("lookups")]
        public async Task<IActionResult> GetLookups(CancellationToken ct)
            => Ok(await _mediator.Send(new GetLegislationLookupsQuery(), ct));

        [HttpPost("lookups/subjects")]
        public async Task<IActionResult> CreateSubject([FromBody] CreateActSubjectRequest request, CancellationToken ct)
        {
            try
            {
                request.UserId = _currentUser.UserId ?? Guid.Empty;
                var created = await _mediator.Send(new CreateActSubjectCommand(request), ct);
                return Ok(created);
            }
            catch (Exception ex)
            {
                return BadRequest(new { error = ex.Message });
            }
        }

        [HttpGet]
        public async Task<IActionResult> Search(
            [FromQuery] string? q = null,
            [FromQuery] string? language = null,
            [FromQuery] string? status = null,
            [FromQuery] Guid? subjectId = null,
            [FromQuery] bool mineOnly = false,
            [FromQuery] bool? isAmending = null,
            [FromQuery] int limit = 100,
            CancellationToken ct = default)
        {
            var filter = new LegislationRecordFilter
            {
                Query = q,
                Language = language,
                StatusCode = status,
                SubjectId = subjectId,
                CreatedBy = mineOnly ? _currentUser.UserId : null,
                IsAmending = isAmending,
                Limit = limit
            };
            return Ok(await _mediator.Send(new SearchLegislationRecordsQuery(filter), ct));
        }

        [HttpGet("{id:guid}")]
        public async Task<IActionResult> GetById(Guid id, CancellationToken ct)
        {
            var detail = await _mediator.Send(new GetLegislationRecordByIdQuery(id), ct);
            return detail == null ? NotFound() : Ok(detail);
        }

        [HttpPut("{id:guid}")]
        public async Task<IActionResult> UpdateMetadata(Guid id, [FromBody] UpdateLegislationMetadataRequest request, CancellationToken ct)
        {
            request.UpdatedBy = _currentUser.UserId ?? Guid.Empty;
            var ok = await _mediator.Send(new UpdateLegislationMetadataCommand(id, request), ct);
            return ok ? Ok(new { success = true }) : NotFound();
        }

        [HttpPut("{id:guid}/sections/{sectionId:guid}")]
        public async Task<IActionResult> UpdateSection(Guid id, Guid sectionId, [FromBody] UpdateSectionRequest request, CancellationToken ct)
        {
            request.UpdatedBy = _currentUser.UserId ?? Guid.Empty;
            var ok = await _mediator.Send(new UpdateLegislationSectionCommand(id, sectionId, request), ct);
            return ok ? Ok(new { success = true }) : NotFound();
        }

        [HttpPost("{id:guid}/preamble")]
        public async Task<IActionResult> UpsertPreamble(Guid id, [FromBody] UpsertPreambleRequest request, CancellationToken ct)
        {
            request.UpdatedBy = _currentUser.UserId ?? Guid.Empty;
            var pid = await _mediator.Send(new UpsertLegislationPreambleCommand(id, request), ct);
            return Ok(new { success = true, legislationPreambleId = pid });
        }

        [HttpDelete("{id:guid}")]
        public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
        {
            var ok = await _mediator.Send(new DeleteLegislationRecordCommand(id, _currentUser.UserId ?? Guid.Empty), ct);
            return ok ? Ok(new { success = true }) : NotFound();
        }

        [HttpGet("{id:guid}/xml")]
        public async Task<IActionResult> DownloadXml(Guid id, CancellationToken ct)
        {
            var xml = await _mediator.Send(new GenerateLegislationXmlQuery(id), ct);
            if (xml == null) return NotFound();
            return File(Encoding.UTF8.GetBytes(xml), "application/xml", $"legislation_{id:N}.xml");
        }

        [HttpGet("{id:guid}/pdf")]
        public async Task<IActionResult> DownloadPdf(Guid id, CancellationToken ct)
        {
            var file = await _mediator.Send(new GetStoredLegislationPdfQuery(id), ct);
            if (file == null) return NotFound();
            return File(file.Value.Bytes, "application/pdf", file.Value.FileName);
        }

        [HttpGet("dashboard")]
        public async Task<IActionResult> GetDashboard(CancellationToken ct)
        {
            var uid = _currentUser.UserId ?? Guid.Empty;
            var uname = _currentUser.Username ?? "User";
            var role = _currentUser.RoleCode ?? "viewer";
            bool canViewAll = string.Equals(role, "admin", StringComparison.OrdinalIgnoreCase)
                || string.Equals(role, "Administrator", StringComparison.OrdinalIgnoreCase)
                || string.Equals(role, "senior_editor", StringComparison.OrdinalIgnoreCase);

            return Ok(await _mediator.Send(new GetUserDashboardQuery(uid, uname, role, canViewAll), ct));
        }

        [HttpGet("my-sections")]
        public async Task<IActionResult> GetMySections([FromQuery] string? q = null, [FromQuery] int limit = 200, CancellationToken ct = default)
        {
            var uid = _currentUser.UserId ?? Guid.Empty;
            return Ok(await _mediator.Send(new GetMySectionsQuery(uid, q, limit), ct));
        }
    }
}
