using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using XMLAutoTagger.Application.Common.Interfaces;
using XMLAutoTagger.Infrastructure.Persistence;

namespace XMLAutoTagger.WebAPI.Pages.StateLegislation;

public class DashboardModel(IPermissionService permissions, ApplicationDbContext context) : PageModel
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
            TotalRecords = await context.Database.SqlQuery<int>($"""
                SELECT count(*)::int AS "Value" FROM state.legislation WHERE deleted_at IS NULL
                """).SingleAsync(ct);

            NeedsReview = await context.Database.SqlQuery<int>($"""
                SELECT count(*)::int AS "Value" FROM state.legislation WHERE deleted_at IS NULL AND status='NEEDS_REVIEW'
                """).SingleAsync(ct);

            Reviewed = await context.Database.SqlQuery<int>($"""
                SELECT count(*)::int AS "Value" FROM state.legislation WHERE deleted_at IS NULL AND status='REVIEWED'
                """).SingleAsync(ct);

            TotalSections = await context.Database.SqlQuery<int>($"""
                SELECT count(*)::int AS "Value" FROM state.sections s
                JOIN state.legislation l ON l.id=s.legislation_id WHERE l.deleted_at IS NULL
                """).SingleAsync(ct);

            TotalSchedules = await context.Database.SqlQuery<int>($"""
                SELECT count(*)::int AS "Value" FROM state.schedules s
                JOIN state.legislation l ON l.id=s.legislation_id WHERE l.deleted_at IS NULL
                """).SingleAsync(ct);

            ByKind = await context.Database.SqlQuery<CountRow>($"""
                SELECT kind AS "Key", count(*)::int AS "Count"
                FROM state.legislation WHERE deleted_at IS NULL
                GROUP BY kind ORDER BY count(*) DESC
                """).ToListAsync(ct);

            ByState = await context.Database.SqlQuery<CountRow>($"""
                SELECT state_code AS "Key", count(*)::int AS "Count"
                FROM state.legislation WHERE deleted_at IS NULL
                GROUP BY state_code ORDER BY count(*) DESC
                """).ToListAsync(ct);

            Recent = await context.Database.SqlQuery<RecentRow>($"""
                SELECT id AS "Id", state_code AS "Code", kind AS "Kind", number AS "Number",
                    title AS "Title", language AS "Language", status AS "Status",
                    revision AS "Revision", created_at AS "Created"
                FROM state.legislation WHERE deleted_at IS NULL
                ORDER BY created_at DESC, id LIMIT 8
                """).ToListAsync(ct);
        }
        catch (PostgresException ex) when (ex.SqlState is "42P01" or "3F000")
        {
            MissingSchema = true;
        }
        return Page();
    }
}
