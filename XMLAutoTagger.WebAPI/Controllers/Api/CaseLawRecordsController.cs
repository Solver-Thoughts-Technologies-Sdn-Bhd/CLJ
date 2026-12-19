using System;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using XMLAutoTagger.Application.Common.Interfaces;
using XMLAutoTagger.Application.Features.CaseLawRecords;
using XMLAutoTagger.Application.Features.CaseLawRecords.Commands;
using XMLAutoTagger.Application.Features.CaseLawRecords.Queries;
using XMLAutoTagger.Domain.Interfaces;

namespace XMLAutoTagger.WebAPI.Controllers.Api
{
    [ApiController]
    [Route("api/v1/caselaw-records")]
    public class CaseLawRecordsController : ControllerBase
    {
        private readonly IMediator _mediator;
        private readonly ICurrentUserService _currentUser;
        private readonly IApplicationDbContext _context;

        public CaseLawRecordsController(IMediator mediator, ICurrentUserService currentUser, IApplicationDbContext context)
        {
            _mediator = mediator;
            _currentUser = currentUser;
            _context = context;
        }

        [HttpGet]
        public async Task<IActionResult> Search(
            [FromQuery] string? q = null,
            [FromQuery] string? publicationType = null,
            [FromQuery] string? courtId = null,
            [FromQuery] Guid? judgeId = null,
            [FromQuery] string? judge = null,
            [FromQuery] Guid? jurisdictionId = null,
            [FromQuery] string? language = null,
            [FromQuery] string? status = null,
            [FromQuery] int? fromYear = null,
            [FromQuery] int? toYear = null,
            [FromQuery] bool mineOnly = false,
            [FromQuery] int limit = 100,
            CancellationToken ct = default)
        {
            var filter = new CaseLawFilter
            {
                Query = q,
                PublicationType = publicationType,
                CourtId = courtId,
                JudgeId = judgeId,
                JudgeName = judge,
                JurisdictionId = jurisdictionId,
                Language = language,
                StatusCode = status,
                FromYear = fromYear,
                ToYear = toYear,
                CreatedBy = mineOnly ? _currentUser.UserId : null,
                Limit = limit
            };
            return Ok(await _mediator.Send(new SearchCaseJudgmentsQuery(filter), ct));
        }

        [HttpGet("dashboard-summary")]
        public async Task<IActionResult> GetDashboardSummary(CancellationToken ct)
        {
            var baseQuery = _context.CaseRecords.AsNoTracking()
                .Where(c => c.DeletedAt == null && c.Active);

            var totalCases = await baseQuery.CountAsync(ct);

            var currentUserId = _currentUser.UserId;
            var uploadedByMe = currentUserId.HasValue
                ? await baseQuery.CountAsync(c => c.CreatedBy == currentUserId.Value, ct)
                : 0;

            var totalJudges = await _context.CaseJudgeLookups.AsNoTracking()
                .CountAsync(j => j.DeletedAt == null && j.Active, ct);

            var judgesWithCases = await _context.CaseJudgeLinks.AsNoTracking()
                .Where(l => l.DeletedAt == null)
                .Select(l => l.JudgeId)
                .Distinct()
                .CountAsync(ct);

            var nowUtc = DateTime.UtcNow;
            var monthStart = new DateTime(nowUtc.Year, nowUtc.Month, 1, 0, 0, 0, DateTimeKind.Utc);
            var monthEnd = monthStart.AddMonths(1);
            var monthStartDate = DateOnly.FromDateTime(monthStart);
            var monthEndDate = DateOnly.FromDateTime(monthEnd);

            var thisMonthCount = await baseQuery.CountAsync(c =>
                (c.JudgementDate != null && c.JudgementDate >= monthStartDate && c.JudgementDate < monthEndDate) ||
                (c.JudgementDate == null && c.CreatedAt >= monthStart && c.CreatedAt < monthEnd), ct);

            var bySeries = await baseQuery
                .GroupBy(c => c.PublicationType)
                .Select(g => new { series = g.Key ?? "OTHER", count = g.Count() })
                .OrderByDescending(x => x.count)
                .ToListAsync(ct);

            var byStatus = await baseQuery
                .GroupBy(c => new
                {
                    code = c.Status != null ? c.Status.CaseStatusCode : "IMPORTED",
                    name = c.Status != null ? c.Status.CaseStatusName : "Imported"
                })
                .Select(g => new { statusCode = g.Key.code, statusName = g.Key.name, count = g.Count() })
                .OrderByDescending(x => x.count)
                .ToListAsync(ct);

            var recent = await baseQuery
                .OrderByDescending(c => c.UpdatedAt)
                .Take(10)
                .Select(c => new
                {
                    c.CaseId,
                    c.PublicationType,
                    DocumentId = c.Variants.Where(v => v.DeletedAt == null).OrderByDescending(v => v.IsPrimary)
                        .Select(v => v.DocumentReference).FirstOrDefault(),
                    CaseNumber = c.Variants.Where(v => v.DeletedAt == null).OrderByDescending(v => v.IsPrimary)
                        .Select(v => v.CaseNumberValue).FirstOrDefault(),
                    Title = c.Variants.Where(v => v.DeletedAt == null).OrderByDescending(v => v.IsPrimary)
                        .Select(v => v.Title != null ? v.Title.TitleText : (v.CitationText ?? v.DocumentReference)).FirstOrDefault(),
                    Court = c.Variants.Where(v => v.DeletedAt == null).OrderByDescending(v => v.IsPrimary)
                        .Select(v => v.CourtNormalizedText).FirstOrDefault(),
                    StatusName = c.Status != null ? c.Status.CaseStatusName : "Imported",
                    UploadedBy = _context.Users.Where(u => u.UserId == c.CreatedBy).Select(u => u.FullName).FirstOrDefault(),
                    c.CreatedAt,
                    c.UpdatedAt
                })
                .ToListAsync(ct);

            return Ok(new
            {
                totalCases,
                uploadedByMe,
                totalJudges,
                judgesWithCases,
                thisMonthCount,
                monthLabel = nowUtc.ToString("MMMM yyyy"),
                bySeries,
                byStatus,
                recent
            });
        }

        [HttpGet("filter-options")]
        public async Task<IActionResult> GetFilterOptions(CancellationToken ct)
        {
            var judges = await _context.CaseJudgeLookups.AsNoTracking()
                .Where(j => j.DeletedAt == null && j.Active)
                .OrderBy(j => j.JudgeName)
                .Select(j => new { j.JudgeId, j.JudgeName })
                .ToListAsync(ct);

            var statuses = await _context.CaseStatuses.AsNoTracking()
                .Where(s => s.DeletedAt == null && s.Active)
                .OrderBy(s => s.DisplayOrder)
                .Select(s => new { statusCode = s.CaseStatusCode, displayName = s.CaseStatusName })
                .ToListAsync(ct);

            var jurisdictions = await _context.Jurisdictions.AsNoTracking()
                .Where(j => j.DeletedAt == null && j.Active)
                .OrderBy(j => j.DisplayOrder)
                .Select(j => new { j.JurisdictionId, j.JurisdictionCode, j.JurisdictionName })
                .ToListAsync(ct);

            return Ok(new { judges, statuses, jurisdictions });
        }

        [HttpGet("export-csv")]
        public async Task<IActionResult> ExportCsv(
            [FromQuery] string? q = null,
            [FromQuery] string? publicationType = null,
            [FromQuery] Guid? judgeId = null,
            [FromQuery] string? judge = null,
            [FromQuery] Guid? jurisdictionId = null,
            [FromQuery] string? language = null,
            [FromQuery] string? status = null,
            [FromQuery] int? fromYear = null,
            [FromQuery] int? toYear = null,
            [FromQuery] bool mineOnly = false,
            CancellationToken ct = default)
        {
            var filter = new CaseLawFilter
            {
                Query = q,
                PublicationType = publicationType,
                JudgeId = judgeId,
                JudgeName = judge,
                JurisdictionId = jurisdictionId,
                Language = language,
                StatusCode = status,
                FromYear = fromYear,
                ToYear = toYear,
                CreatedBy = mineOnly ? _currentUser.UserId : null,
                Limit = 500
            };
            var rows = await _mediator.Send(new SearchCaseJudgmentsQuery(filter), ct);
            string Csv(string? v) => "\"" + (v ?? "").Replace("\"", "\"\"") + "\"";

            var sb = new StringBuilder();
            sb.AppendLine("DocumentId,PublicationType,CaseNumber,Title,Court,Judge,JudgmentDate,Language,Status,Parties,Paragraphs,Tables,CreatedAt");
            foreach (var r in rows)
            {
                sb.AppendLine(string.Join(",",
                    Csv(r.DocumentId), Csv(r.PublicationType), Csv(r.CaseNumber), Csv(r.Title),
                    Csv(r.Court), Csv(r.Judge), Csv(r.JudgmentDate), Csv(r.Language),
                    Csv(r.StatusName), r.PartyCount, r.StructureCount, r.ExtractedTableCount,
                    Csv(r.CreatedAt.ToString("yyyy-MM-dd HH:mm"))));
            }
            return File(Encoding.UTF8.GetBytes(sb.ToString()), "text/csv", $"caselaw_export_{DateTime.UtcNow:yyyyMMdd_HHmm}.csv");
        }

        [HttpGet("judges-summary")]
        public async Task<IActionResult> GetJudgesSummary([FromQuery] string? q = null, CancellationToken ct = default)
        {
            var judgeQuery = _context.CaseJudgeLookups.AsNoTracking()
                .Where(j => j.DeletedAt == null && j.Active);
            if (!string.IsNullOrWhiteSpace(q))
            {
                var term = q.Trim().ToLower();
                judgeQuery = judgeQuery.Where(j => j.JudgeName.ToLower().Contains(term));
            }

            var judges = await judgeQuery.OrderBy(j => j.JudgeName)
                .Select(j => new
                {
                    j.JudgeId,
                    j.JudgeName,
                    CaseCount = _context.CaseJudgeLinks.Count(l => l.DeletedAt == null && l.JudgeId == j.JudgeId),
                    Designations = _context.CaseJudgeLinks
                        .Where(l => l.DeletedAt == null && l.JudgeId == j.JudgeId && l.Designation != null)
                        .Select(l => l.Designation!.JudgeDesignationName)
                        .Distinct()
                        .ToList(),
                    Courts = _context.CaseJudgeLinks
                        .Where(l => l.DeletedAt == null && l.JudgeId == j.JudgeId && l.Variant != null)
                        .Select(l => l.Variant!.CourtNormalizedText)
                        .Distinct()
                        .Take(3)
                        .ToList()
                })
                .ToListAsync(ct);

            return Ok(judges);
        }

        [HttpGet("calendar")]
        public async Task<IActionResult> GetCalendar([FromQuery] int? year = null, [FromQuery] int? month = null, CancellationToken ct = default)
        {
            int y = year ?? DateTime.UtcNow.Year;
            int m = month is >= 1 and <= 12 ? month.Value : DateTime.UtcNow.Month;
            var start = new DateTime(y, m, 1, 0, 0, 0, DateTimeKind.Utc);
            var end = start.AddMonths(1);
            var startDate = DateOnly.FromDateTime(start);
            var endDate = DateOnly.FromDateTime(end);

            var items = await _context.CaseRecords.AsNoTracking()
                .Where(c => c.DeletedAt == null && c.Active && (
                    (c.JudgementDate != null && c.JudgementDate >= startDate && c.JudgementDate < endDate) ||
                    (c.JudgementDate == null && c.CreatedAt >= start && c.CreatedAt < end)))
                .OrderBy(c => c.JudgementDate ?? DateOnly.FromDateTime(c.CreatedAt))
                .Select(c => new
                {
                    c.CaseId,
                    c.PublicationType,
                    EventDate = (c.JudgementDate != null ? c.JudgementDate.Value.ToString("yyyy-MM-dd") : c.CreatedAt.ToString("yyyy-MM-dd")),
                    DateSource = c.JudgementDate != null ? "Judgment Date" : "Uploaded Date",
                    Title = c.Variants.Where(v => v.DeletedAt == null).OrderByDescending(v => v.IsPrimary)
                        .Select(v => v.Title != null ? v.Title.TitleText : (v.CitationText ?? v.DocumentReference)).FirstOrDefault(),
                    CaseNumber = c.Variants.Where(v => v.DeletedAt == null).OrderByDescending(v => v.IsPrimary)
                        .Select(v => v.CaseNumberValue).FirstOrDefault(),
                    Court = c.Variants.Where(v => v.DeletedAt == null).OrderByDescending(v => v.IsPrimary)
                        .Select(v => v.CourtNormalizedText).FirstOrDefault(),
                    StatusName = c.Status != null ? c.Status.CaseStatusName : "Imported"
                })
                .ToListAsync(ct);

            return Ok(new { year = y, month = m, events = items });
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
            var res = await _mediator.Send(new GetCaseXmlQuery(id), ct);
            if (res == null) return NotFound();
            return File(Encoding.UTF8.GetBytes(res.Value.XmlContent), "application/xml", res.Value.FileName);
        }

        [HttpGet("{id:guid}/pdf")]
        public async Task<IActionResult> DownloadPdf(Guid id, CancellationToken ct)
        {
            var file = await _mediator.Send(new GetCasePdfFileQuery(id), ct);
            if (file == null) return NotFound();
            return File(file.Value.Bytes, "application/pdf", file.Value.FileName);
        }
    }
}
