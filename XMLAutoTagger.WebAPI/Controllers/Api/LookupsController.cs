using System;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using XMLAutoTagger.Application.Common.Interfaces;
using XMLAutoTagger.Application.Features.Lookups;
using XMLAutoTagger.Application.Features.Lookups.Commands;
using XMLAutoTagger.Application.Features.Lookups.Queries;

namespace XMLAutoTagger.WebAPI.Controllers.Api
{
    [ApiController]
    [Route("api/v1/lookups")]
    [Produces("application/json")]
    public class LookupsController : ControllerBase
    {
        private readonly IMediator _mediator;
        private readonly ICurrentUserService _currentUser;
        private readonly IPermissionService _permissionService;

        public LookupsController(
            IMediator mediator,
            ICurrentUserService currentUser,
            IPermissionService permissionService)
        {
            _mediator = mediator;
            _currentUser = currentUser;
            _permissionService = permissionService;
        }

        private Guid Uid => _currentUser.UserId ?? Guid.Empty;

        private async Task<bool> CanEditAsync()
            => await _permissionService.CanCurrentUserEditScreenAsync("lookup_management")
               || await _permissionService.CanCurrentUserEditScreenAsync("user_management")
               || await _permissionService.CanCurrentUserEditScreenAsync("legislation_records");

        [HttpGet]
        public async Task<ActionResult<AllLookupsAdminDto>> GetAll(CancellationToken ct)
            => Ok(await _mediator.Send(new GetAllLookupsAdminQuery(), ct));

        // ---- Jurisdictions ----
        [HttpPost("jurisdictions")]
        public async Task<IActionResult> CreateJurisdiction([FromBody] UpsertJurisdictionRequest req, CancellationToken ct)
        {
            if (!await CanEditAsync()) return StatusCode(StatusCodes.Status403Forbidden, new { message = "View-only permission." });
            try { return Ok(new { id = await _mediator.Send(new CreateJurisdictionCommand(req, Uid), ct), success = true }); }
            catch (Exception ex) { return BadRequest(new { message = ex.Message }); }
        }

        [HttpPut("jurisdictions/{id:guid}")]
        public async Task<IActionResult> UpdateJurisdiction(Guid id, [FromBody] UpsertJurisdictionRequest req, CancellationToken ct)
        {
            if (!await CanEditAsync()) return StatusCode(StatusCodes.Status403Forbidden, new { message = "View-only permission." });
            try { return await _mediator.Send(new UpdateJurisdictionCommand(id, req, Uid), ct) ? Ok(new { success = true }) : NotFound(); }
            catch (Exception ex) { return BadRequest(new { message = ex.Message }); }
        }

        [HttpDelete("jurisdictions/{id:guid}")]
        public async Task<IActionResult> DeleteJurisdiction(Guid id, CancellationToken ct)
        {
            if (!await CanEditAsync()) return StatusCode(StatusCodes.Status403Forbidden, new { message = "View-only permission." });
            return await _mediator.Send(new DeleteJurisdictionCommand(id, Uid), ct) ? Ok(new { success = true }) : NotFound();
        }

        // ---- File Categories ----
        [HttpPost("categories")]
        public async Task<IActionResult> CreateCategory([FromBody] UpsertFileCategoryRequest req, CancellationToken ct)
        {
            if (!await CanEditAsync()) return StatusCode(StatusCodes.Status403Forbidden, new { message = "View-only permission." });
            try { return Ok(new { id = await _mediator.Send(new CreateFileCategoryCommand(req, Uid), ct), success = true }); }
            catch (Exception ex) { return BadRequest(new { message = ex.Message }); }
        }

        [HttpPut("categories/{id:guid}")]
        public async Task<IActionResult> UpdateCategory(Guid id, [FromBody] UpsertFileCategoryRequest req, CancellationToken ct)
        {
            if (!await CanEditAsync()) return StatusCode(StatusCodes.Status403Forbidden, new { message = "View-only permission." });
            try { return await _mediator.Send(new UpdateFileCategoryCommand(id, req, Uid), ct) ? Ok(new { success = true }) : NotFound(); }
            catch (Exception ex) { return BadRequest(new { message = ex.Message }); }
        }

        [HttpDelete("categories/{id:guid}")]
        public async Task<IActionResult> DeleteCategory(Guid id, CancellationToken ct)
        {
            if (!await CanEditAsync()) return StatusCode(StatusCodes.Status403Forbidden, new { message = "View-only permission." });
            return await _mediator.Send(new DeleteFileCategoryCommand(id, Uid), ct) ? Ok(new { success = true }) : NotFound();
        }

        // ---- File Types ----
        [HttpPost("types")]
        public async Task<IActionResult> CreateType([FromBody] UpsertFileTypeRequest req, CancellationToken ct)
        {
            if (!await CanEditAsync()) return StatusCode(StatusCodes.Status403Forbidden, new { message = "View-only permission." });
            try { return Ok(new { id = await _mediator.Send(new CreateFileTypeCommand(req, Uid), ct), success = true }); }
            catch (Exception ex) { return BadRequest(new { message = ex.Message }); }
        }

        [HttpPut("types/{id:guid}")]
        public async Task<IActionResult> UpdateType(Guid id, [FromBody] UpsertFileTypeRequest req, CancellationToken ct)
        {
            if (!await CanEditAsync()) return StatusCode(StatusCodes.Status403Forbidden, new { message = "View-only permission." });
            try { return await _mediator.Send(new UpdateFileTypeCommand(id, req, Uid), ct) ? Ok(new { success = true }) : NotFound(); }
            catch (Exception ex) { return BadRequest(new { message = ex.Message }); }
        }

        [HttpDelete("types/{id:guid}")]
        public async Task<IActionResult> DeleteType(Guid id, CancellationToken ct)
        {
            if (!await CanEditAsync()) return StatusCode(StatusCodes.Status403Forbidden, new { message = "View-only permission." });
            return await _mediator.Send(new DeleteFileTypeCommand(id, Uid), ct) ? Ok(new { success = true }) : NotFound();
        }

        // ---- Extraction Statuses ----
        [HttpPost("statuses")]
        public async Task<IActionResult> CreateStatus([FromBody] UpsertExtractionStatusRequest req, CancellationToken ct)
        {
            if (!await CanEditAsync()) return StatusCode(StatusCodes.Status403Forbidden, new { message = "View-only permission." });
            try { return Ok(new { id = await _mediator.Send(new CreateExtractionStatusCommand(req, Uid), ct), success = true }); }
            catch (Exception ex) { return BadRequest(new { message = ex.Message }); }
        }

        [HttpPut("statuses/{id:guid}")]
        public async Task<IActionResult> UpdateStatus(Guid id, [FromBody] UpsertExtractionStatusRequest req, CancellationToken ct)
        {
            if (!await CanEditAsync()) return StatusCode(StatusCodes.Status403Forbidden, new { message = "View-only permission." });
            try { return await _mediator.Send(new UpdateExtractionStatusCommand(id, req, Uid), ct) ? Ok(new { success = true }) : NotFound(); }
            catch (Exception ex) { return BadRequest(new { message = ex.Message }); }
        }

        [HttpDelete("statuses/{id:guid}")]
        public async Task<IActionResult> DeleteStatus(Guid id, CancellationToken ct)
        {
            if (!await CanEditAsync()) return StatusCode(StatusCodes.Status403Forbidden, new { message = "View-only permission." });
            return await _mediator.Send(new DeleteExtractionStatusCommand(id, Uid), ct) ? Ok(new { success = true }) : NotFound();
        }

        // ---- Act Subjects ----
        [HttpPost("subjects")]
        public async Task<IActionResult> CreateSubject([FromBody] UpsertActSubjectRequest req, CancellationToken ct)
        {
            if (!await CanEditAsync()) return StatusCode(StatusCodes.Status403Forbidden, new { message = "View-only permission." });
            try { return Ok(new { id = await _mediator.Send(new CreateActSubjectAdminCommand(req, Uid), ct), success = true }); }
            catch (Exception ex) { return BadRequest(new { message = ex.Message }); }
        }

        [HttpPut("subjects/{id:guid}")]
        public async Task<IActionResult> UpdateSubject(Guid id, [FromBody] UpsertActSubjectRequest req, CancellationToken ct)
        {
            if (!await CanEditAsync()) return StatusCode(StatusCodes.Status403Forbidden, new { message = "View-only permission." });
            try { return await _mediator.Send(new UpdateActSubjectAdminCommand(id, req, Uid), ct) ? Ok(new { success = true }) : NotFound(); }
            catch (Exception ex) { return BadRequest(new { message = ex.Message }); }
        }

        [HttpDelete("subjects/{id:guid}")]
        public async Task<IActionResult> DeleteSubject(Guid id, CancellationToken ct)
        {
            if (!await CanEditAsync()) return StatusCode(StatusCodes.Status403Forbidden, new { message = "View-only permission." });
            return await _mediator.Send(new DeleteActSubjectAdminCommand(id, Uid), ct) ? Ok(new { success = true }) : NotFound();
        }
    }
}
