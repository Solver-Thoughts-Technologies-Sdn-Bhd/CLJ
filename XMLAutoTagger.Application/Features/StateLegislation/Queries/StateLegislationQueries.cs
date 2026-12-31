using System;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using MediatR;
using Microsoft.EntityFrameworkCore;
using XMLAutoTagger.Domain.Interfaces;

namespace XMLAutoTagger.Application.Features.StateLegislation.Queries;

public sealed record SearchStateRecordsQuery(
    string? StateCode, string? Kind, string? Language, int? Year,
    string? Status, string? Search, int Offset, int PageSize) : IRequest<System.Collections.Generic.List<StateRecordRowDto>>;

public class SearchStateRecordsQueryHandler(IApplicationDbContext context)
    : IRequestHandler<SearchStateRecordsQuery, System.Collections.Generic.List<StateRecordRowDto>>
{
    public async Task<System.Collections.Generic.List<StateRecordRowDto>> Handle(SearchStateRecordsQuery q, CancellationToken ct)
    {
        var query = context.StateLegislationRecords
            .AsNoTracking()
            .Where(x => x.DeletedAt == null);

        if (!string.IsNullOrEmpty(q.StateCode)) query = query.Where(x => x.StateCode == q.StateCode);
        if (!string.IsNullOrEmpty(q.Kind)) query = query.Where(x => x.Kind == q.Kind);
        if (!string.IsNullOrEmpty(q.Language)) query = query.Where(x => x.Language == q.Language);
        if (q.Year != null) query = query.Where(x => x.DocumentYear == q.Year);
        if (!string.IsNullOrEmpty(q.Status)) query = query.Where(x => x.Status == q.Status);
        if (!string.IsNullOrWhiteSpace(q.Search))
        {
            var term = q.Search.Trim().ToLower();
            query = query.Where(x => x.Number.ToLower().Contains(term) || x.Title.ToLower().Contains(term));
        }

        return await query
            .OrderByDescending(x => x.CreatedAt)
            .ThenBy(x => x.Id)
            .Skip(q.Offset)
            .Take(q.PageSize + 1)
            .Select(x => new StateRecordRowDto(
                x.Id, x.StateCode, x.Kind, x.Title, x.Number,
                x.DocumentYear, x.Language, x.Status, x.CreatedAt, x.Revision))
            .ToListAsync(ct);
    }
}

public sealed record GetStateRecordByIdQuery(Guid Id) : IRequest<StateRecordFullDto?>;

public class GetStateRecordByIdQueryHandler(IApplicationDbContext context)
    : IRequestHandler<GetStateRecordByIdQuery, StateRecordFullDto?>
{
    public async Task<StateRecordFullDto?> Handle(GetStateRecordByIdQuery req, CancellationToken ct)
    {
        var leg = await context.StateLegislationRecords
            .AsNoTracking()
            .Include(x => x.File)
            .FirstOrDefaultAsync(x => x.Id == req.Id && x.DeletedAt == null, ct);

        if (leg is null) return null;

        var note = await context.StateReviewHistories
            .AsNoTracking()
            .Where(h => h.LegislationId == leg.Id && h.Revision == leg.Revision)
            .Select(h => h.Note)
            .FirstOrDefaultAsync(ct) ?? "";

        var detail = new StateRecordDetailDto(
            leg.Id, leg.XmlName, leg.StateCode, leg.Kind, leg.Language,
            leg.DocumentYear, leg.Number, leg.Title, leg.XmlContent, leg.Warnings,
            note, leg.Status, leg.Revision, leg.File?.FileName ?? "");

        var preamble = await context.StatePreambles
            .AsNoTracking()
            .Where(p => p.LegislationId == leg.Id)
            .Select(p => p.Content)
            .FirstOrDefaultAsync(ct);

        StateAmendmentDto? amendment = null;
        if (leg.Kind == "STATEAMENDING")
        {
            amendment = await context.StateAmendments
                .AsNoTracking()
                .Where(a => a.LegislationId == leg.Id)
                .Select(a => new StateAmendmentDto(a.PrincipalNumber, a.PrincipalTitle, a.PrincipalReference))
                .FirstOrDefaultAsync(ct);
        }

        string? subsidiaryParent = null;
        if (leg.Kind == "STATESUBSIDIARY")
        {
            subsidiaryParent = await context.StateSubsidiaries
                .AsNoTracking()
                .Where(s => s.LegislationId == leg.Id)
                .Select(s => s.ParentReference ?? "")
                .FirstOrDefaultAsync(ct);
        }

        var sections = await context.StateSections
            .AsNoTracking()
            .Where(s => s.LegislationId == leg.Id)
            .OrderBy(s => s.Ordinal)
            .Select(s => new StateSectionDto(s.Ordinal, s.Number, s.Title, s.Content))
            .ToListAsync(ct);

        var paragraphs = await context.StateParagraphs
            .AsNoTracking()
            .Where(p => p.LegislationId == leg.Id)
            .OrderBy(p => p.SectionOrdinal)
            .ThenBy(p => p.Ordinal)
            .Select(p => new StateParagraphDto(p.SectionOrdinal, p.Ordinal, p.Content))
            .ToListAsync(ct);

        var schedules = await context.StateSchedules
            .AsNoTracking()
            .Where(s => s.LegislationId == leg.Id)
            .OrderBy(s => s.Ordinal)
            .Select(s => new StateScheduleDto(s.Ordinal, s.Content))
            .ToListAsync(ct);

        var scheduleTables = await context.StateScheduleTables
            .AsNoTracking()
            .Where(t => t.LegislationId == leg.Id)
            .OrderBy(t => t.ScheduleOrdinal)
            .ThenBy(t => t.Ordinal)
            .Select(t => new StateScheduleTableDto(t.ScheduleOrdinal, t.Ordinal, t.Content))
            .ToListAsync(ct);

        return new StateRecordFullDto(detail, preamble, amendment, subsidiaryParent, sections, paragraphs, schedules, scheduleTables);
    }
}

public sealed record GetStateDocumentFileQuery(Guid Id, bool Pdf) : IRequest<StateFileDownloadDto?>;

public class GetStateDocumentFileQueryHandler(IApplicationDbContext context)
    : IRequestHandler<GetStateDocumentFileQuery, StateFileDownloadDto?>
{
    public async Task<StateFileDownloadDto?> Handle(GetStateDocumentFileQuery req, CancellationToken ct)
    {
        if (req.Pdf)
        {
            var pdfBytes = await context.StateLegislationRecords
                .AsNoTracking()
                .Where(l => l.Id == req.Id && l.DeletedAt == null)
                .Join(context.StateDocumentFiles.AsNoTracking(),
                    l => l.FileId,
                    f => f.Id,
                    (l, f) => f.Pdf)
                .FirstOrDefaultAsync(ct);

            return pdfBytes is null ? null : new StateFileDownloadDto(pdfBytes, $"{req.Id}.pdf", "application/pdf");
        }

        var xml = await context.StateLegislationRecords
            .AsNoTracking()
            .Where(l => l.Id == req.Id && l.DeletedAt == null)
            .Select(l => l.XmlContent)
            .FirstOrDefaultAsync(ct);

        if (xml is null) return null;
        var rootName = XElement.Parse(xml).Name.LocalName;
        return new StateFileDownloadDto(Encoding.UTF8.GetBytes(xml), $"{rootName}.xml", "application/xml");
    }
}

public sealed record GetStateDashboardQuery : IRequest<StateDashboardDto>;

public class GetStateDashboardQueryHandler(IApplicationDbContext context)
    : IRequestHandler<GetStateDashboardQuery, StateDashboardDto>
{
    public async Task<StateDashboardDto> Handle(GetStateDashboardQuery req, CancellationToken ct)
    {
        var liveQuery = context.StateLegislationRecords.AsNoTracking().Where(l => l.DeletedAt == null);

        var total = await liveQuery.CountAsync(ct);
        var needsReview = await liveQuery.CountAsync(l => l.Status == "NEEDS_REVIEW", ct);
        var reviewed = await liveQuery.CountAsync(l => l.Status == "REVIEWED", ct);

        var totalSections = await context.StateSections
            .AsNoTracking()
            .Join(liveQuery, s => s.LegislationId, l => l.Id, (s, l) => s)
            .CountAsync(ct);

        var totalSchedules = await context.StateSchedules
            .AsNoTracking()
            .Join(liveQuery, s => s.LegislationId, l => l.Id, (s, l) => s)
            .CountAsync(ct);

        var byKind = await liveQuery
            .GroupBy(l => l.Kind)
            .Select(g => new StateCountDto(g.Key, g.Count()))
            .OrderByDescending(x => x.Count)
            .ToListAsync(ct);

        var byState = await liveQuery
            .GroupBy(l => l.StateCode)
            .Select(g => new StateCountDto(g.Key, g.Count()))
            .OrderByDescending(x => x.Count)
            .ToListAsync(ct);

        var recent = await liveQuery
            .OrderByDescending(l => l.CreatedAt)
            .ThenBy(l => l.Id)
            .Take(8)
            .Select(l => new StateRecordRowDto(
                l.Id, l.StateCode, l.Kind, l.Title, l.Number,
                l.DocumentYear, l.Language, l.Status, l.CreatedAt, l.Revision))
            .ToListAsync(ct);

        return new StateDashboardDto(total, needsReview, reviewed, totalSections, totalSchedules, byKind, byState, recent);
    }
}
