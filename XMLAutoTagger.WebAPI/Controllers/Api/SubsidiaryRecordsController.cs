using System;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using XMLAutoTagger.Application.Common.Interfaces;
using XMLAutoTagger.Application.Features.SubsidiaryRecords;
using XMLAutoTagger.Application.Features.SubsidiaryRecords.Commands;
using XMLAutoTagger.Application.Features.SubsidiaryRecords.Queries;

namespace XMLAutoTagger.WebAPI.Controllers.Api
{
    [ApiController]
    [Route("api/v1/subsidiary-records")]
    public class SubsidiaryRecordsController : ControllerBase
    {
        private readonly IMediator _mediator;
        private readonly ICurrentUserService _currentUser;

        public SubsidiaryRecordsController(IMediator mediator, ICurrentUserService currentUser)
        {
            _mediator = mediator;
            _currentUser = currentUser;
        }

        [HttpGet]
        public async Task<IActionResult> Search(
            [FromQuery] string? q = null,
            [FromQuery] string? puKind = null,
            [FromQuery] string? language = null,
            [FromQuery] string? status = null,
            [FromQuery] Guid? subjectId = null,
            [FromQuery] bool mineOnly = false,
            [FromQuery] int limit = 100,
            CancellationToken ct = default)
        {
            var filter = new SubsidiaryFilter
            {
                Query = q,
                PuKind = puKind,
                Language = language,
                StatusCode = status,
                SubjectId = subjectId,
                CreatedBy = mineOnly ? _currentUser.UserId : null,
                Limit = limit
            };
            return Ok(await _mediator.Send(new SearchSubsidiaryRecordsQuery(filter), ct));
        }

        [HttpGet("{id:guid}")]
        public async Task<IActionResult> GetById(Guid id, CancellationToken ct)
        {
            var detail = await _mediator.Send(new GetSubsidiaryRecordByIdQuery(id), ct);
            return detail == null ? NotFound() : Ok(detail);
        }

        [HttpPut("{id:guid}")]
        public async Task<IActionResult> UpdateMetadata(Guid id, [FromBody] UpdateSubsidiaryMetadataRequest request, CancellationToken ct)
        {
            request.UpdatedBy = _currentUser.UserId ?? Guid.Empty;
            var ok = await _mediator.Send(new UpdateSubsidiaryMetadataCommand(id, request), ct);
            return ok ? Ok(new { success = true }) : NotFound();
        }

        [HttpPut("{id:guid}/sections/{sectionId:guid}")]
        public async Task<IActionResult> UpdateSection(Guid id, Guid sectionId, [FromBody] UpdateSubsidiarySectionRequest request, CancellationToken ct)
        {
            request.UpdatedBy = _currentUser.UserId ?? Guid.Empty;
            var ok = await _mediator.Send(new UpdateSubsidiarySectionCommand(id, sectionId, request), ct);
            return ok ? Ok(new { success = true }) : NotFound();
        }

        [HttpDelete("{id:guid}")]
        public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
        {
            var ok = await _mediator.Send(new DeleteSubsidiaryRecordCommand(id, _currentUser.UserId ?? Guid.Empty), ct);
            return ok ? Ok(new { success = true }) : NotFound();
        }

        [HttpGet("{id:guid}/xml")]
        public async Task<IActionResult> DownloadXml(Guid id, CancellationToken ct)
        {
            var xml = await _mediator.Send(new GenerateSubsidiaryXmlQuery(id), ct);
            if (xml == null) return NotFound();
            return File(Encoding.UTF8.GetBytes(xml), "application/xml", $"subsidiary_{id:N}.xml");
        }

        [HttpGet("{id:guid}/pdf")]
        public async Task<IActionResult> DownloadPdf(Guid id, CancellationToken ct)
        {
            var file = await _mediator.Send(new GetStoredSubsidiaryPdfQuery(id), ct);
            if (file == null) return NotFound();
            return File(file.Value.Bytes, "application/pdf", file.Value.FileName);
        }
    }
}
