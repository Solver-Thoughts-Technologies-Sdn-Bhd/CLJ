using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Npgsql;
using XMLAutoTagger.Application.Common.Interfaces;
using XMLAutoTagger.Infrastructure.Persistence;
using XMLAutoTagger.Infrastructure.Services.GazetteTagging.Services;
using XMLAutoTagger.Infrastructure.Services.StateLegislation;

namespace XMLAutoTagger.WebAPI.Pages.StateLegislation;

[RequestSizeLimit(52 * 1024 * 1024)]
public class IndexModel(IPermissionService permissions, ICurrentUserService user, ApplicationDbContext db,
    IPdfTaggingService tagger, ILogger<IndexModel> logger) : PageModel
{
    public bool CanSave { get; private set; }
    public async Task<IActionResult> OnGetAsync()
    {
        if (!await permissions.CanCurrentUserViewScreenAsync("state_tagger")) return Forbid();
        CanSave = await permissions.CanCurrentUserEditScreenAsync("state_tagger");
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(IFormFile? pdf, string stateCode, string kind,
        string language, bool save, CancellationToken ct)
    {
        if (user.UserId is not Guid actor || !await permissions.CanCurrentUserViewScreenAsync("state_tagger")
            || (save && !await permissions.CanCurrentUserEditScreenAsync("state_tagger"))) return Forbid();
        if (pdf == null || pdf.Length is <= 0 or > 52428800 ||
            !Path.GetExtension(pdf.FileName).Equals(".pdf", StringComparison.OrdinalIgnoreCase))
            return BadRequest("Choose a PDF up to 50 MB.");
        if (string.IsNullOrEmpty(stateCode) || !StateDocument.States.ContainsKey(stateCode)
            || language is not ("ENGLISH" or "MALAY") || kind is not ("STATEENACTMENT" or "STATEAMENDING"))
            return BadRequest("Choose a state, supported document type and language.");

        using var stream = new MemoryStream();
        await pdf.CopyToAsync(stream, ct);
        stream.Position = 0;
        List<StateDocument> records;
        PdfTaggingResult result;
        try
        {
            // Both layouts use the state-only parser. The federal amendment path is excluded.
            result = tagger.GenerateTaggedXml(stream, DocumentKind.StateEnactment,
                language == "MALAY" ? DocLanguage.Malay : DocLanguage.English);
            if (!result.IsValid) return BadRequest(string.Join("\n", result.ValidationErrors));
            if (result.Documents.Count == 0) return BadRequest("No matching enactments were extracted.");
            records = result.Documents.Select(d => StateDocument.Validate(d, stateCode, kind, language, result.ExtractedLines)).ToList();
        }
        catch (InvalidDataException e) { return BadRequest(e.Message); }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            logger.LogWarning(e, "State PDF extraction failed");
            return BadRequest("Unable to extract this PDF. Check that it contains readable text.");
        }

        var message = "Preview only. No records saved.";
        if (save)
        {
            try
            {
                await StateArchive.SaveAsync(db, records, Path.GetFileName(pdf.FileName), stream.ToArray(), actor, ct);
                message = $"Saved {records.Count} document(s) for review.";
            }
            catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.UniqueViolation)
            {
                message = "A document already exists. No files from this batch were added.";
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                logger.LogError(e, "State archive save failed");
                message = "Save could not be confirmed. Check State Records and the state schema before retrying.";
            }
        }
        return new JsonResult(new { message, result.Documents, result.ValidationWarnings, result.Notes });
    }
}
