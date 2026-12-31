using MediatR;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Npgsql;
using XMLAutoTagger.Application.Common.Interfaces;
using XMLAutoTagger.Application.Features.StateLegislation.Commands;
using XMLAutoTagger.Application.Features.StateLegislation.Queries;

namespace XMLAutoTagger.WebAPI.Pages.StateLegislation;

public class RecordsModel(IPermissionService permissions, ICurrentUserService user, IMediator mediator) : PageModel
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
                var full = await mediator.Send(new GetStateRecordByIdQuery(id.Value), ct);
                if (full is null) return NotFound();

                var d = full.Detail;
                Selected = new Detail(d.Id, d.Name, d.Code, d.Kind, d.Language, d.Year, d.Number,
                    d.Title, d.Xml, d.Warnings, d.Note, d.Status, d.Revision, d.Source);
                PreambleContent = full.PreambleContent;
                Amendment = full.Amendment is null ? null
                    : new AmendmentRow(full.Amendment.PrincipalNumber, full.Amendment.PrincipalTitle, full.Amendment.PrincipalReference);
                SubsidiaryParent = full.SubsidiaryParent;
                Sections = full.Sections.Select(s => new SectionRow(s.Ordinal, s.Number, s.Title, s.Content)).ToList();
                Paragraphs = full.Paragraphs.Select(p => new ParagraphRow(p.SectionOrdinal, p.Ordinal, p.Content)).ToList();
                Schedules = full.Schedules.Select(s => new ScheduleRow(s.Ordinal, s.Content)).ToList();
                ScheduleTables = full.ScheduleTables.Select(t => new ScheduleTableRow(t.ScheduleOrdinal, t.Ordinal, t.Content)).ToList();
                return Page();
            }

            Offset = Math.Clamp(Offset, 0, int.MaxValue - PageSize);
            var rows = await mediator.Send(new SearchStateRecordsQuery(StateCode, Kind, Language, Year, Status, Search, Offset, PageSize), ct);
            Rows = rows.Select(x => new Row(x.Id, x.Code, x.Kind, x.Title, x.Number, x.Year, x.Language, x.Status, x.Created, x.Revision)).ToList();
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
        var file = await mediator.Send(new GetStateDocumentFileQuery(id, pdf), ct);
        if (file is null) return NotFound();

        if (pdf && inline)
        {
            Response.Headers["Content-Disposition"] = $"inline; filename=\"{file.FileName}\"";
            return File(file.Content, file.ContentType);
        }
        return File(file.Content, file.ContentType, file.FileName);
    }

    public async Task<IActionResult> OnPostReviewAsync(Guid id, int revision, string decision, string? title,
        string? number, int? year, string? note, string? principalNumber, string? principalTitle,
        string? principalReference, CancellationToken ct)
    {
        if (user.UserId is not Guid actor || !await permissions.CanCurrentUserEditScreenAsync("state_records"))
            return Forbid();

        var result = await mediator.Send(new SaveStateReviewCommand(
            id, revision, actor, decision, title, number, year, note,
            principalNumber, principalTitle, principalReference), ct);

        if (!result.Success)
            return result.Error is null ? StatusCode(result.StatusCode) : StatusCode(result.StatusCode, result.Error);

        if (decision == "DELETE")
            return RedirectToPage("./Records");

        TempData["SavedMessage"] = decision == "SAVE" ? "Metadata saved." : $"Status updated to {decision.Replace('_', ' ')}.";
        return RedirectToPage("./Records", new { id, tab = "meta" });
    }

    public async Task<IActionResult> OnPostSavePreambleAsync(Guid id, string? preambleContent, CancellationToken ct)
    {
        if (user.UserId is null || !await permissions.CanCurrentUserEditScreenAsync("state_records"))
            return Forbid();

        await mediator.Send(new SaveStatePreambleCommand(id, preambleContent), ct);
        TempData["SavedMessage"] = "Preamble updated.";
        return RedirectToPage("./Records", new { id, tab = "preamble" });
    }

    public async Task<IActionResult> OnPostSaveSectionAsync(Guid id, int ordinal, string? sectionNumber,
        string? sectionTitle, string? sectionContent, CancellationToken ct)
    {
        if (user.UserId is null || !await permissions.CanCurrentUserEditScreenAsync("state_records"))
            return Forbid();

        await mediator.Send(new SaveStateSectionCommand(id, ordinal, sectionNumber, sectionTitle, sectionContent), ct);
        TempData["SavedMessage"] = $"Section {ordinal} updated.";
        return RedirectToPage("./Records", new { id, tab = "sections" });
    }
}
