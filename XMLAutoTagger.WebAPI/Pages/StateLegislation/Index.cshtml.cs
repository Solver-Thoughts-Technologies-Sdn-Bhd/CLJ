using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Npgsql;
using XMLAutoTagger.Application.Common.Interfaces;
using XMLAutoTagger.Infrastructure.Persistence;
using XMLAutoTagger.Infrastructure.Services.GazetteTagging.Services;
using XMLAutoTagger.Infrastructure.Services.StateLegislation;

namespace XMLAutoTagger.WebAPI.Pages.StateLegislation;

[RequestSizeLimit(52 * 1024 * 1024)]
public class IndexModel(
    IPermissionService permissions,
    ICurrentUserService user,
    ApplicationDbContext db,
    IPdfTaggingService fallbackTagger,
    IWebHostEnvironment env,
    ILogger<IndexModel> logger) : PageModel
{
    public bool CanSave { get; private set; }

    public async Task<IActionResult> OnGetAsync()
    {
        if (!await permissions.CanCurrentUserViewScreenAsync("state_tagger")) return Forbid();
        CanSave = await permissions.CanCurrentUserEditScreenAsync("state_tagger");
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(
        IFormFile? pdf,
        IFormFile? metadata,
        string stateCode,
        string kind,
        string language,
        bool save,
        CancellationToken ct)
    {
        if (user.UserId is not Guid actor
            || !await permissions.CanCurrentUserViewScreenAsync("state_tagger")
            || (save && !await permissions.CanCurrentUserEditScreenAsync("state_tagger")))
            return Forbid();

        if (pdf == null || pdf.Length is <= 0 or > 52428800
            || !Path.GetExtension(pdf.FileName).Equals(".pdf", StringComparison.OrdinalIgnoreCase))
            return BadRequest("Choose a PDF up to 50 MB.");

        if (string.IsNullOrEmpty(stateCode)
            || !StateDocument.States.ContainsKey(stateCode)
            || language is not ("AUTO" or "ENGLISH" or "MALAY")
            || kind is not ("STATEENACTMENT" or "STATEAMENDING" or "STATESUBSIDIARY"))
            return BadRequest("Choose a state, supported document type, and language.");

        using var pdfStream = new MemoryStream();
        await pdf.CopyToAsync(pdfStream, ct);
        var pdfBytes = pdfStream.ToArray();

        byte[]? metaBytes = null;
        if (metadata is { Length: > 0 })
        {
            using var metaStream = new MemoryStream();
            await metadata.CopyToAsync(metaStream, ct);
            metaBytes = metaStream.ToArray();
        }
        else
        {
            // Auto-load bundled metadata sidecar when filename matches a checked-in LegalXml sample PDF
            var baseName = Path.GetFileNameWithoutExtension(pdf.FileName);
            var bundledMeta = Path.Combine(
                env.ContentRootPath, "..", "LegalXml.StateLegislation", "LegalXml.StateLegislation",
                "samples", "metadata", baseName + ".meta.json");
            if (System.IO.File.Exists(bundledMeta))
                metaBytes = await System.IO.File.ReadAllBytesAsync(bundledMeta, ct);
        }

        var configDir = Path.Combine(env.ContentRootPath, "Config", "StateLegislation");
        if (!Directory.Exists(configDir))
            configDir = Path.Combine(AppContext.BaseDirectory, "Config", "StateLegislation");

        LegalXmlStateExtractorResult? result = null;
        string parserUsed = "LegalXml (Golden Parser)";

        // 1) Try LegalXml.StateLegislation golden parser first
        try
        {
            var extractor = new LegalXmlStateExtractorService(configDir);
            result = await extractor.ExtractAsync(pdfBytes, pdf.FileName, stateCode, kind, language, metaBytes, ct);
        }
        catch (InvalidDataException ex)
        {
            logger.LogInformation("LegalXml parser returned no match for {File}: {Reason}. Trying shared EnactmentParser fallback.", pdf.FileName, ex.Message);
            if (kind == "STATESUBSIDIARY")
                return BadRequest($"LegalXml Subsidiary parser could not extract this PDF: {ex.Message}");
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            logger.LogWarning(e, "LegalXml parser failed for {File}; trying fallback", pdf.FileName);
            if (kind == "STATESUBSIDIARY")
                return BadRequest("Unable to extract this Subsidiary PDF. Check that it contains searchable text.");
        }

        // 2) Fallback to shared EnactmentParser for other Malaysian state PDFs (Perak, Kedah, Negeri Sembilan, etc.)
        if (result == null || result.Records.Count == 0)
        {
            try
            {
                var docLang = language == "MALAY" ? DocLanguage.Malay : DocLanguage.English;
                using var ms = new MemoryStream(pdfBytes);
                var fb = fallbackTagger.GenerateTaggedXml(ms, DocumentKind.StateEnactment, docLang);
                if (!fb.IsValid) return BadRequest(string.Join("\n", fb.ValidationErrors));
                if (fb.Documents.Count == 0) return BadRequest("No matching state enactments were extracted by either parser.");

                var validated = fb.Documents
                    .Select(d => StateDocument.Validate(d, stateCode, kind, docLang == DocLanguage.Malay ? "MALAY" : "ENGLISH", fb.ExtractedLines))
                    .ToList();

                result = new LegalXmlStateExtractorResult
                {
                    Records = validated,
                    Warnings = fb.ValidationWarnings.ToList(),
                    Notes = new[] { "Extracted using shared EnactmentParser (fallback — PDF layout did not match LegalXml golden rules)." }.Concat(fb.Notes).ToList()
                };
                parserUsed = "EnactmentParser (Shared Fallback)";
            }
            catch (InvalidDataException e) { return BadRequest(e.Message); }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                logger.LogWarning(e, "Fallback state PDF extraction failed");
                return BadRequest("Unable to extract this PDF. Check that it contains searchable text.");
            }
        }

        var message = $"Preview only [{parserUsed}]. Extracted {result.Records.Count} document(s). No records saved.";
        if (save)
        {
            try
            {
                await StateArchive.SaveAsync(db, result.Records, Path.GetFileName(pdf.FileName), pdfBytes, actor, ct);
                message = $"Saved {result.Records.Count} document(s) to State Records [{parserUsed}].";
            }
            catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.UniqueViolation)
            {
                message = "A document already exists in State Records. No files from this batch were added.";
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                logger.LogError(e, "State archive save failed");
                message = "Save could not be confirmed. Check State Records and the state schema before retrying.";
            }
        }

        return new JsonResult(new
        {
            message,
            parserUsed,
            documents = result.Records.Select(r => new
            {
                number = r.Document.Number,
                title = r.Document.Title,
                fileName = r.Document.FileName,
                language = r.Language,
                stateCode = r.Code,
                year = r.Year,
                xml = r.Document.Xml,
                warnings = r.Document.Warnings
            }),
            validationWarnings = result.Warnings,
            notes = result.Notes
        });
    }
}
