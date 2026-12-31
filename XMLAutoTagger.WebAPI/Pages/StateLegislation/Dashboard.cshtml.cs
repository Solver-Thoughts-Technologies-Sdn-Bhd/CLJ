using MediatR;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Npgsql;
using XMLAutoTagger.Application.Common.Interfaces;
using XMLAutoTagger.Application.Features.StateLegislation.Queries;

namespace XMLAutoTagger.WebAPI.Pages.StateLegislation;

public class DashboardModel(IPermissionService permissions, IMediator mediator) : PageModel
{
    public sealed record CountRow(string Key, int Count);
    public sealed record RecentRow(Guid Id, string Code, string Kind, string Number, string Title,
        string Language, string Status, int Revision, DateTime Created);

    public int TotalRecords { get; private set; }
    public int NeedsReview { get; private set; }
    public int Reviewed { get; private set; }
    public int TotalSections { get; private set; }
    public int TotalSchedules { get; private set; }
    public List<CountRow> ByKind { get; private set; } = [];
    public List<CountRow> ByState { get; private set; } = [];
    public List<RecentRow> Recent { get; private set; } = [];
    public bool MissingSchema { get; private set; }

    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        if (!await permissions.CanCurrentUserViewScreenAsync("state_records")) return Forbid();
        try
        {
            var d = await mediator.Send(new GetStateDashboardQuery(), ct);
            TotalRecords = d.TotalRecords;
            NeedsReview = d.NeedsReview;
            Reviewed = d.Reviewed;
            TotalSections = d.TotalSections;
            TotalSchedules = d.TotalSchedules;
            ByKind = d.ByKind.Select(x => new CountRow(x.Key, x.Count)).ToList();
            ByState = d.ByState.Select(x => new CountRow(x.Key, x.Count)).ToList();
            Recent = d.Recent.Select(x => new RecentRow(x.Id, x.Code, x.Kind, x.Number, x.Title, x.Language, x.Status, x.Revision, x.Created)).ToList();
        }
        catch (PostgresException ex) when (ex.SqlState is "42P01" or "3F000")
        {
            MissingSchema = true;
        }
        return Page();
    }
}
