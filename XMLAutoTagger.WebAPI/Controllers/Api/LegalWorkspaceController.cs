using System;
using System.Linq;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using XMLAutoTagger.Application.Common.Interfaces;
using XMLAutoTagger.Application.Features.LegalPdf.DTOs;

namespace XMLAutoTagger.WebAPI.Controllers.Api
{
    [ApiController]
    [Route("api/legal-workspace")]
    public class LegalWorkspaceController : ControllerBase
    {
        private readonly ILegalWorkspaceService _workspaceService;

        public LegalWorkspaceController(ILegalWorkspaceService workspaceService)
        {
            _workspaceService = workspaceService;
        }

        [HttpGet("dashboard")]
        [ProducesResponseType(typeof(WorkspaceDashboardDto), StatusCodes.Status200OK)]
        public IActionResult GetDashboard()
        {
            return Ok(_workspaceService.GetDashboard());
        }

        [HttpGet("cases")]
        [ProducesResponseType(typeof(WorkspaceSearchResultDto), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public IActionResult SearchCases([FromQuery] CaseSearchQueryDto query)
        {
            if (query.FromYear.HasValue && query.ToYear.HasValue && query.FromYear > query.ToYear)
            {
                return BadRequest(new { message = "From year must not be later than To year." });
            }

            return Ok(_workspaceService.SearchCases(query));
        }

        [HttpGet("cases/export")]
        public IActionResult ExportCases([FromQuery] CaseSearchQueryDto query)
        {
            if (query.FromYear.HasValue && query.ToYear.HasValue && query.FromYear > query.ToYear)
            {
                return BadRequest(new { message = "Invalid year range." });
            }

            var csvBytes = _workspaceService.ExportCasesCsv(query);
            return File(csvBytes, "text/csv; charset=utf-8", "case-search-results.csv");
        }

        [HttpGet("cases/{id:int}")]
        [ProducesResponseType(typeof(CaseDetailsResultDto), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public IActionResult GetCaseDetails(int id)
        {
            var details = _workspaceService.GetCaseDetails(id);
            if (details == null) return NotFound();
            return Ok(details);
        }

        [HttpGet("judges")]
        [ProducesResponseType(typeof(JudgeWorkspaceResultDto), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public IActionResult GetJudges(
            [FromQuery] int? id = null,
            [FromQuery] string? judgeSearch = null,
            [FromQuery] string status = "All",
            [FromQuery] int page = 1)
        {
            if (status != "All" && !LegalCaseStatuses.All.Contains(status))
            {
                return BadRequest(new { message = "Unsupported case status." });
            }

            var result = _workspaceService.GetJudges(id, judgeSearch, status, page);
            if (id.HasValue && result == null) return NotFound();
            return Ok(result);
        }

        [HttpGet("calendar")]
        [ProducesResponseType(typeof(CalendarWorkspaceResultDto), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public IActionResult GetCalendar([FromQuery] int? year = null, [FromQuery] int? month = null)
        {
            if (year is < 1900 or > 2100 || month is < 1 or > 12)
            {
                return BadRequest(new { message = "Invalid calendar month." });
            }

            return Ok(_workspaceService.GetCalendar(year, month));
        }
    }
}
