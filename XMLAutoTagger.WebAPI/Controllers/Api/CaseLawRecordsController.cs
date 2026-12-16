using System;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using XMLAutoTagger.Application.Common.Interfaces;
using XMLAutoTagger.Application.Features.CaseLawRecords;
using XMLAutoTagger.Application.Features.CaseLawRecords.Commands;
using XMLAutoTagger.Application.Features.CaseLawRecords.Queries;

namespace XMLAutoTagger.WebAPI.Controllers.Api
{
    [ApiController]
    [Route("api/v1/caselaw-records")]
    public class CaseLawRecordsController : ControllerBase
    {
        private readonly IMediator _mediator;
        private readonly ICurrentUserService _currentUser;

        public CaseLawRecordsController(IMediator mediator, ICurrentUserService currentUser)
        {
            _mediator = mediator;
            _currentUser = currentUser;
        }

        [HttpGet]
        public async Task<IActionResult> Search(
            [FromQuery] string? q = null,
            [FromQuery] string? publicationType = null,
            [FromQuery] string? courtId = null,
            [FromQuery] string? language = null,
            [FromQuery] string? status = null,
            [FromQuery] bool mineOnly = false,
            [FromQuery] int limit = 100,
            CancellationToken ct = default)
        {
            var filter = new CaseLawFilter
            {
                Query = q,
                PublicationType = publicationType,
                CourtId = courtId,
                Language = language,
                StatusCode = status,
                CreatedBy = mineOnly ? _currentUser.UserId : null,
                Limit = limit
            };
            return Ok(await _mediator.Send(new SearchCaseJudgmentsQuery(filter), ct));
        }

        [HttpGet("{id:guid}")]
        public async Task<IActionResult> GetById(Guid id, CancellationToken ct)
        {
            var detail = await _mediator.Send(new GetCaseJudgmentByIdQuery(id), ct);
            return detail == null ? NotFound() : Ok(detail);
        }

        [HttpPut("{id:guid}")]
        public async Task<IActionResult> UpdateMetadata(Guid id, [FromBody] UpdateCaseJudgmentMetadataRequest request, CancellationToken ct)
        {
            request.UpdatedBy = _currentUser.UserId ?? Guid.Empty;
            var ok = await _mediator.Send(new UpdateCaseJudgmentMetadataCommand(id, request), ct);
            return ok ? Ok(new { success = true }) : NotFound();
        }

        [HttpDelete("{id:guid}")]
        public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
        {
            var ok = await _mediator.Send(new DeleteCaseJudgmentCommand(id, _currentUser.UserId ?? Guid.Empty), ct);
            return ok ? Ok(new { success = true }) : NotFound();
        }

        [HttpGet("{id:guid}/xml")]
        public async Task<IActionResult> DownloadXml(Guid id, CancellationToken ct)
        {
            var xml = await _mediator.Send(new GenerateCaseJudgmentXmlQuery(id), ct);
            if (xml == null) return NotFound();
            return File(Encoding.UTF8.GetBytes(xml), "application/xml", $"caselaw_{id:N}.xml");
        }

        [HttpGet("{id:guid}/pdf")]
        public async Task<IActionResult> DownloadPdf(Guid id, CancellationToken ct)
        {
            var file = await _mediator.Send(new GetStoredCaseJudgmentPdfQuery(id), ct);
            if (file == null) return NotFound();
            return File(file.Value.Bytes, "application/pdf", file.Value.FileName);
        }
    }
}
