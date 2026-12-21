using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using XMLAutoTagger.Application.Common.Interfaces;
using XMLAutoTagger.Infrastructure.Persistence;

namespace XMLAutoTagger.WebAPI.Pages.StateLegislation;

public class RecordsModel(IPermissionService permissions, ICurrentUserService user, ApplicationDbContext context) : PageModel
{
    public sealed record Row(Guid Id, string Code, string Kind, string Title, string Number,
        int? Year, string Language, string Status, DateTime Created, int Revision);
    public sealed record Detail(Guid Id, string Name, string Title, string Xml, string Warnings, string Note,
        string Status, int Revision, string Source);

    [BindProperty(SupportsGet = true)] public string? StateCode { get; set; }
    [BindProperty(SupportsGet = true)] public string? Kind { get; set; }
    [BindProperty(SupportsGet = true)] public string? Language { get; set; }
    [BindProperty(SupportsGet = true)] public int? Year { get; set; }
    [BindProperty(SupportsGet = true)] public string? Status { get; set; }
    [BindProperty(SupportsGet = true)] public string? Search { get; set; }
    [BindProperty(SupportsGet = true)] public int Offset { get; set; }
    public List<Row> Rows { get; private set; } = [];
    public Detail? Selected { get; private set; }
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
                    SELECT l.id AS "Id", l.xml_name AS "Name", l.title AS "Title", l.xml_content AS "Xml",
                        l.warnings AS "Warnings", coalesce(h.note,'') AS "Note", l.status AS "Status",
                        l.revision AS "Revision", f.file_name AS "Source"
                    FROM state.legislation l JOIN state.document_files f ON f.id=l.file_id
                    LEFT JOIN state.review_history h ON h.legislation_id=l.id AND h.revision=l.revision
                    WHERE l.id={id.Value} AND l.deleted_at IS NULL
                    """).SingleOrDefaultAsync(ct);
                return Selected == null ? NotFound() : Page();
            }

            Offset = Math.Clamp(Offset, 0, int.MaxValue - PageSize);
            var query = context.Database.SqlQueryRaw<Row>("""
                SELECT id AS "Id", state_code AS "Code", kind AS "Kind", title AS "Title",
                    number AS "Number", document_year AS "Year", language AS "Language",
                    status AS "Status", created_at AS "Created", revision AS "Revision"
                FROM state.legislation WHERE deleted_at IS NULL
                """);
            if (StateCode != null) query = query.Where(x => x.Code == StateCode);
            if (Kind != null) query = query.Where(x => x.Kind == Kind);
            if (Language != null) query = query.Where(x => x.Language == Language);
            if (Year != null) query = query.Where(x => x.Year == Year);
            if (Status != null) query = query.Where(x => x.Status == Status);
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

    public async Task<IActionResult> OnGetDownloadAsync(Guid id, bool pdf, CancellationToken ct)
    {
        if (!await permissions.CanCurrentUserViewScreenAsync("state_records")) return Forbid();
        if (pdf)
        {
            var source = await context.Database.SqlQuery<byte[]>($"""
                SELECT f.pdf AS "Value" FROM state.document_files f
                JOIN state.legislation l ON l.file_id=f.id WHERE l.id={id} AND l.deleted_at IS NULL
                """).SingleOrDefaultAsync(ct);
            return source == null ? NotFound() : File(source, "application/pdf", $"{id}.pdf");
        }
        var xml = await context.Database.SqlQuery<string>($"""
            SELECT xml_content AS "Value" FROM state.legislation WHERE id={id} AND deleted_at IS NULL
            """).SingleOrDefaultAsync(ct);
        return xml == null ? NotFound() : File(System.Text.Encoding.UTF8.GetBytes(xml), "application/xml",
            System.Xml.Linq.XElement.Parse(xml).Name.LocalName + ".xml");
    }

    public async Task<IActionResult> OnPostReviewAsync(Guid id, int revision, string decision, string? title, string? note, CancellationToken ct)
    {
        if (user.UserId is not Guid actor || !await permissions.CanCurrentUserEditScreenAsync("state_records"))
            return Forbid();
        if (decision is not ("REVIEWED" or "NEEDS_REVIEW" or "DELETE") || note?.Length > 4000)
            return BadRequest();
        var previous = await context.Database.SqlQuery<string>($"""
            SELECT xml_content AS "Value" FROM state.legislation
            WHERE id={id} AND revision={revision} AND deleted_at IS NULL
            """).SingleOrDefaultAsync(ct);
        if (previous == null) return StatusCode(409, "Record changed. Refresh before reviewing again.");
        var root = System.Xml.Linq.XElement.Parse(previous, System.Xml.Linq.LoadOptions.PreserveWhitespace);
        var titleElement = root.Element("LEGISLATION")?.Element("TITLE");
        if (titleElement == null) return BadRequest("The XML title is missing.");
        var originalTitle = titleElement.Value;
        title = decision == "DELETE" ? originalTitle : title?.Trim() ?? "";
        if (title.Length > 2000 || (decision == "REVIEWED" && title.Length == 0))
            return BadRequest("Enter a title of up to 2000 characters before marking reviewed.");
        titleElement.Value = title;
        var xml = originalTitle == title ? previous : root.ToString(System.Xml.Linq.SaveOptions.DisableFormatting);
        var count = await context.Database.ExecuteSqlInterpolatedAsync($"""
            WITH changed AS (
                UPDATE state.legislation SET revision=revision+1, title={title}, xml_content={xml},
                    status=CASE WHEN {decision}='DELETE' THEN status ELSE {decision} END,
                    deleted_at=CASE WHEN {decision}='DELETE' THEN now() ELSE NULL END
                WHERE id={id} AND revision={revision} AND deleted_at IS NULL
                RETURNING id,revision
            )
            INSERT INTO state.review_history(legislation_id,revision,actor_id,action,note,previous_title,new_title)
            SELECT id,revision,{actor},{decision},{note ?? ""},{originalTitle},{title} FROM changed
            """, ct);
        if (count != 1) return StatusCode(409, "Record changed. Refresh before reviewing again.");
        return RedirectToPage("./Records");
    }
}
