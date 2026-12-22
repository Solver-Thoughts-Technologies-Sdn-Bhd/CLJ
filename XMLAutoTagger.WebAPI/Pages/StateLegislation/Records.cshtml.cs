using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using System.Xml.Linq;
using XMLAutoTagger.Application.Common.Interfaces;
using XMLAutoTagger.Infrastructure.Persistence;

namespace XMLAutoTagger.WebAPI.Pages.StateLegislation;

public class RecordsModel(IPermissionService permissions, ICurrentUserService user, ApplicationDbContext context) : PageModel
{
    public sealed record Row(Guid Id, string Code, string Kind, string Title, string Number,
        int? Year, string Language, string Status, DateTime Created, int Revision);

    public sealed record Detail(Guid Id, string Name, string Code, string Kind, string Language,
        int? Year, string Number, string Title, string Xml, string Warnings, string Note,
        string Status, int Revision, string Source);

    public sealed record AmendmentRow(string? PrincipalNumber, string? PrincipalTitle, string? PrincipalReference);
    public sealed record SectionRow(int Ordinal, string? Number, string? Title, string Content);
    public sealed record ParagraphRow(int SectionOrdinal, int Ordinal, string Content);
    public sealed record ScheduleRow(int Ordinal, string Content);
    public sealed record ScheduleTableRow(int ScheduleOrdinal, int Ordinal, string Content);

    [BindProperty(SupportsGet = true)] public string? StateCode { get; set; }
    [BindProperty(SupportsGet = true)] public string? Kind { get; set; }
    [BindProperty(SupportsGet = true)] public string? Language { get; set; }
    [BindProperty(SupportsGet = true)] public int? Year { get; set; }
    [BindProperty(SupportsGet = true)] public string? Status { get; set; }
    [BindProperty(SupportsGet = true)] public string? Search { get; set; }
    [BindProperty(SupportsGet = true)] public int Offset { get; set; }
    [BindProperty(SupportsGet = true)] public string? Tab { get; set; }

    public List<Row> Rows { get; private set; } = [];
    public Detail? Selected { get; private set; }
    public string? PreambleContent { get; private set; }
    public AmendmentRow? Amendment { get; private set; }
    public string? SubsidiaryParent { get; private set; }
    public List<SectionRow> Sections { get; private set; } = [];
    public List<ParagraphRow> Paragraphs { get; private set; } = [];
    public List<ScheduleRow> Schedules { get; private set; } = [];
    public List<ScheduleTableRow> ScheduleTables { get; private set; } = [];
    public bool CanEdit { get; private set; }
    public bool MissingSchema { get; private set; }
    public const int PageSize = 25;

    public async Task<IActionResult> OnGetAsync(Guid? id, CancellationToken ct)
    {
        if (!await permissions.CanCurrentUserViewScreenAsync("state_records")) return Forbid();
        CanEdit = await permissions.CanCurrentUserEditScreenAsync("state_records");
        try
        {
            if (id.HasValue)
            {
                Selected = await context.Database.SqlQuery<Detail>($"""
                    SELECT l.id AS "Id", l.xml_name AS "Name", l.state_code AS "Code", l.kind AS "Kind",
                        l.language AS "Language", l.document_year AS "Year", l.number AS "Number",
                        l.title AS "Title", l.xml_content AS "Xml", l.warnings AS "Warnings",
                        coalesce(h.note,'') AS "Note", l.status AS "Status",
                        l.revision AS "Revision", f.file_name AS "Source"
                    FROM state.legislation l JOIN state.document_files f ON f.id=l.file_id
                    LEFT JOIN state.review_history h ON h.legislation_id=l.id AND h.revision=l.revision
                    WHERE l.id={id.Value} AND l.deleted_at IS NULL
                    """).SingleOrDefaultAsync(ct);

                if (Selected == null) return NotFound();

                PreambleContent = await context.Database.SqlQuery<string>($"""
                    SELECT content AS "Value" FROM state.preamble WHERE legislation_id={id.Value}
                    """).SingleOrDefaultAsync(ct);

                if (Selected.Kind == "STATEAMENDING")
                {
                    Amendment = await context.Database.SqlQuery<AmendmentRow>($"""
                        SELECT principal_number AS "PrincipalNumber",
                            principal_title AS "PrincipalTitle",
                            principal_reference AS "PrincipalReference"
                        FROM state.amendment WHERE legislation_id={id.Value}
                        """).SingleOrDefaultAsync(ct);
                }

                if (Selected.Kind == "STATESUBSIDIARY")
                {
                    SubsidiaryParent = await context.Database.SqlQuery<string>($"""
                        SELECT coalesce(parent_reference,'') AS "Value" FROM state.subsidiary WHERE legislation_id={id.Value}
                        """).SingleOrDefaultAsync(ct);
                }

                Sections = await context.Database.SqlQuery<SectionRow>($"""
                    SELECT ordinal AS "Ordinal", number AS "Number", title AS "Title", content AS "Content"
                    FROM state.sections WHERE legislation_id={id.Value} ORDER BY ordinal
                    """).ToListAsync(ct);

                Paragraphs = await context.Database.SqlQuery<ParagraphRow>($"""
                    SELECT section_ordinal AS "SectionOrdinal", ordinal AS "Ordinal", content AS "Content"
                    FROM state.paragraphs WHERE legislation_id={id.Value} ORDER BY section_ordinal, ordinal
                    """).ToListAsync(ct);

                Schedules = await context.Database.SqlQuery<ScheduleRow>($"""
                    SELECT ordinal AS "Ordinal", content AS "Content"
                    FROM state.schedules WHERE legislation_id={id.Value} ORDER BY ordinal
                    """).ToListAsync(ct);

                ScheduleTables = await context.Database.SqlQuery<ScheduleTableRow>($"""
                    SELECT schedule_ordinal AS "ScheduleOrdinal", ordinal AS "Ordinal", content AS "Content"
                    FROM state.schedule_tables WHERE legislation_id={id.Value} ORDER BY schedule_ordinal, ordinal
                    """).ToListAsync(ct);

                return Page();
            }

            Offset = Math.Clamp(Offset, 0, int.MaxValue - PageSize);
            var query = context.Database.SqlQueryRaw<Row>("""
                SELECT id AS "Id", state_code AS "Code", kind AS "Kind", title AS "Title",
                    number AS "Number", document_year AS "Year", language AS "Language",
                    status AS "Status", created_at AS "Created", revision AS "Revision"
                FROM state.legislation WHERE deleted_at IS NULL
                """);
            if (!string.IsNullOrEmpty(StateCode)) query = query.Where(x => x.Code == StateCode);
            if (!string.IsNullOrEmpty(Kind)) query = query.Where(x => x.Kind == Kind);
            if (!string.IsNullOrEmpty(Language)) query = query.Where(x => x.Language == Language);
            if (Year != null) query = query.Where(x => x.Year == Year);
            if (!string.IsNullOrEmpty(Status)) query = query.Where(x => x.Status == Status);
            if (!string.IsNullOrWhiteSpace(Search))
            {
                var term = "%" + Search.Trim() + "%";
                query = query.Where(x => EF.Functions.ILike(x.Number, term) || EF.Functions.ILike(x.Title, term));
            }
            Rows = await query.OrderByDescending(x => x.Created).ThenBy(x => x.Id)
                .Skip(Offset).Take(PageSize + 1).ToListAsync(ct);
        }
        catch (PostgresException ex) when (ex.SqlState is "42P01" or "3F000")
        {
            MissingSchema = true;
        }
        return Page();
    }

    public async Task<IActionResult> OnGetDownloadAsync(Guid id, bool pdf, bool inline = false, CancellationToken ct = default)
    {
        if (!await permissions.CanCurrentUserViewScreenAsync("state_records")) return Forbid();
        if (pdf)
        {
            var source = await context.Database.SqlQuery<byte[]>($"""
                SELECT f.pdf AS "Value" FROM state.document_files f
                JOIN state.legislation l ON l.file_id=f.id WHERE l.id={id} AND l.deleted_at IS NULL
                """).SingleOrDefaultAsync(ct);
            if (source == null) return NotFound();
            if (inline)
            {
                Response.Headers["Content-Disposition"] = $"inline; filename=\"{id}.pdf\"";
                return File(source, "application/pdf");
            }
            return File(source, "application/pdf", $"{id}.pdf");
        }
        var xml = await context.Database.SqlQuery<string>($"""
            SELECT xml_content AS "Value" FROM state.legislation WHERE id={id} AND deleted_at IS NULL
            """).SingleOrDefaultAsync(ct);
        return xml == null ? NotFound() : File(System.Text.Encoding.UTF8.GetBytes(xml), "application/xml",
            XElement.Parse(xml).Name.LocalName + ".xml");
    }

    public async Task<IActionResult> OnPostReviewAsync(Guid id, int revision, string decision, string? title,
        string? number, int? year, string? note, string? principalNumber, string? principalTitle,
        string? principalReference, CancellationToken ct)
    {
        if (user.UserId is not Guid actor || !await permissions.CanCurrentUserEditScreenAsync("state_records"))
            return Forbid();
        if (decision is not ("SAVE" or "REVIEWED" or "NEEDS_REVIEW" or "DELETE") || note?.Length > 4000)
            return BadRequest();

        var previous = await context.Database.SqlQuery<string>($"""
            SELECT xml_content AS "Value" FROM state.legislation
            WHERE id={id} AND revision={revision} AND deleted_at IS NULL
            """).SingleOrDefaultAsync(ct);
        if (previous == null) return StatusCode(409, "Record changed. Refresh before reviewing again.");

        var root = XElement.Parse(previous, LoadOptions.PreserveWhitespace);
        var legEl = root.Element("LEGISLATION");
        var titleElement = legEl?.Element("TITLE");
        var originalTitle = titleElement?.Value ?? "";
        title = decision == "DELETE" ? originalTitle : (title?.Trim() ?? "");
        if (title.Length > 2000 || (decision == "REVIEWED" && title.Length == 0))
            return BadRequest("Enter a title of up to 2000 characters before marking reviewed.");

        if (titleElement != null && decision != "DELETE")
            titleElement.Value = title;

        var xml = originalTitle == title ? previous : root.ToString(SaveOptions.DisableFormatting);
        var newStatusExpr = decision is "REVIEWED" or "NEEDS_REVIEW" ? decision : null;

        var count = await context.Database.ExecuteSqlInterpolatedAsync($"""
            WITH changed AS (
                UPDATE state.legislation SET
                    revision = revision + 1,
                    title = {title},
                    number = CASE WHEN {string.IsNullOrWhiteSpace(number)} THEN number ELSE {number?.Trim() ?? ""} END,
                    document_year = coalesce({year}, document_year),
                    xml_content = {xml},
                    status = coalesce({newStatusExpr}, status),
                    deleted_at = CASE WHEN {decision}='DELETE' THEN now() ELSE NULL END
                WHERE id={id} AND revision={revision} AND deleted_at IS NULL
                RETURNING id, revision
            )
            INSERT INTO state.review_history(legislation_id,revision,actor_id,action,note,previous_title,new_title)
            SELECT id,revision,{actor},{decision},{note ?? ""},{originalTitle},{title} FROM changed
            """, ct);

        if (count != 1) return StatusCode(409, "Record changed. Refresh before reviewing again.");

        if (decision != "DELETE" && (principalNumber != null || principalTitle != null || principalReference != null))
        {
            await context.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE state.amendment SET
                    principal_number = coalesce({principalNumber?.Trim()}, principal_number),
                    principal_title = coalesce({principalTitle?.Trim()}, principal_title),
                    principal_reference = coalesce({principalReference?.Trim()}, principal_reference)
                WHERE legislation_id={id}
                """, ct);
        }

        if (decision == "DELETE")
            return RedirectToPage("./Records");

        TempData["SavedMessage"] = decision == "SAVE" ? "Metadata saved." : $"Status updated to {decision.Replace('_', ' ')}.";
        return RedirectToPage("./Records", new { id, tab = "meta" });
    }

    public async Task<IActionResult> OnPostSavePreambleAsync(Guid id, string? preambleContent, CancellationToken ct)
    {
        if (user.UserId is null || !await permissions.CanCurrentUserEditScreenAsync("state_records"))
            return Forbid();

        var val = preambleContent ?? "";
        await context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO state.preamble(legislation_id, content) VALUES ({id}, {val})
            ON CONFLICT (legislation_id) DO UPDATE SET content = EXCLUDED.content
            """, ct);

        TempData["SavedMessage"] = "Preamble updated.";
        return RedirectToPage("./Records", new { id, tab = "preamble" });
    }

    public async Task<IActionResult> OnPostSaveSectionAsync(Guid id, int ordinal, string? sectionNumber,
        string? sectionTitle, string? sectionContent, CancellationToken ct)
    {
        if (user.UserId is null || !await permissions.CanCurrentUserEditScreenAsync("state_records"))
            return Forbid();

        await context.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE state.sections SET
                number = {sectionNumber?.Trim() ?? ""},
                title = {sectionTitle?.Trim() ?? ""},
                content = {sectionContent ?? ""}
            WHERE legislation_id={id} AND ordinal={ordinal}
            """, ct);

        TempData["SavedMessage"] = $"Section {ordinal} updated.";
        return RedirectToPage("./Records", new { id, tab = "sections" });
    }
}
