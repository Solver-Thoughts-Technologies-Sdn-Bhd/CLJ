using EjtAdmin.Application.Common.Interfaces;
using EjtAdmin.Domain.Enums;
using MediatR;

namespace EjtAdmin.Application.Features.EjtIssues.Queries;

public record SearchEjtIssuesQuery(EjtStatus? Status = null, string? Query = null, int? Year = null) : IRequest<IReadOnlyList<EjtIssueSummaryDto>>;

public class SearchEjtIssuesHandler : IRequestHandler<SearchEjtIssuesQuery, IReadOnlyList<EjtIssueSummaryDto>>
{
    private readonly IEjtIssueStore _store;
    public SearchEjtIssuesHandler(IEjtIssueStore store) => _store = store;

    public async Task<IReadOnlyList<EjtIssueSummaryDto>> Handle(SearchEjtIssuesQuery req, CancellationToken ct)
    {
        var items = await _store.GetAllAsync(req.Status, req.Query, req.Year);
        return items.Select(x => x.ToSummary()).ToList();
    }
}

public record GetEjtIssueByIdQuery(int Id) : IRequest<EjtIssueDetailDto?>;

public class GetEjtIssueByIdHandler : IRequestHandler<GetEjtIssueByIdQuery, EjtIssueDetailDto?>
{
    private readonly IEjtIssueStore _store;
    private readonly IEjtHtmlSanitizer _sanitizer;
    private readonly IEjtTemplateService _templates;

    public GetEjtIssueByIdHandler(IEjtIssueStore store, IEjtHtmlSanitizer sanitizer, IEjtTemplateService templates)
    {
        _store = store;
        _sanitizer = sanitizer;
        _templates = templates;
    }

    public async Task<EjtIssueDetailDto?> Handle(GetEjtIssueByIdQuery req, CancellationToken ct)
    {
        var i = await _store.GetByIdAsync(req.Id);
        if (i is null) return null;
        var tpl = _templates.Find(i.TemplateId) ?? _templates.Find("standard");
        return new EjtIssueDetailDto(
            i.Id, i.Revision, i.IssueDate, i.Year, i.IssueNo, i.IssueName, i.Note, i.Status.ToString(),
            i.HasExtraction, i.Citation, i.CaseStatus, i.Title, i.Court, i.Judges, i.CaseNumber,
            i.JudgmentDate, i.Subject, i.Headnotes, i.JudgmentHtml,
            _sanitizer.Sanitize(i.Subject),
            _sanitizer.Sanitize(i.Headnotes),
            _sanitizer.Sanitize(i.JudgmentHtml),
            i.OriginalFileName, i.HasPdf || i.PdfBytes is { Length: > 0 },
            i.TemplateId, tpl?.CssClass ?? "jt-standard",
            i.ReviewerComment, i.CreatedByName, i.CreatedAt, i.UpdatedAt);
    }
}

public record GetEjtDashboardSummaryQuery : IRequest<EjtDashboardSummaryDto>;

public class GetEjtDashboardSummaryHandler : IRequestHandler<GetEjtDashboardSummaryQuery, EjtDashboardSummaryDto>
{
    private readonly IEjtIssueStore _store;
    public GetEjtDashboardSummaryHandler(IEjtIssueStore store) => _store = store;

    public async Task<EjtDashboardSummaryDto> Handle(GetEjtDashboardSummaryQuery req, CancellationToken ct)
    {
        var all = await _store.GetAllAsync();
        var draft = all.Count(i => i.Status is EjtStatus.Draft or EjtStatus.New);
        var inReview = all.Count(i => i.Status == EjtStatus.InReview);
        var approved = all.Count(i => i.Status == EjtStatus.Approved);
        var byStatus = new List<EjtStatusCountDto>
        {
            new("Draft / New", draft),
            new("InReview", inReview),
            new("Approved", approved)
        };
        return new EjtDashboardSummaryDto(
            all.Count, draft, inReview, approved, byStatus,
            all.Take(8).Select(x => x.ToSummary()).ToList());
    }
}

public record GetEjtTemplatesQuery : IRequest<IReadOnlyList<WebpageTemplate>>;

public class GetEjtTemplatesHandler : IRequestHandler<GetEjtTemplatesQuery, IReadOnlyList<WebpageTemplate>>
{
    private readonly IEjtTemplateService _templates;
    public GetEjtTemplatesHandler(IEjtTemplateService templates) => _templates = templates;

    public Task<IReadOnlyList<WebpageTemplate>> Handle(GetEjtTemplatesQuery req, CancellationToken ct) =>
        Task.FromResult(_templates.GetAll());
}
