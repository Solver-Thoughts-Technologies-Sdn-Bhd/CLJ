using System.Text.RegularExpressions;
using System.Xml.Linq;
using LegalXml.Contracts;
using LegalXml.Infrastructure.Configuration;
using LegalXml.Infrastructure.Language;
using LegalXml.Infrastructure.Text;
using LegalXml.Parsers.StateEnactment;
using LegalXml.Parsers.StateEnactmentAmendment;
using LegalXml.Parsers.StateSubsidiary;
using XMLAutoTagger.Infrastructure.Services.GazetteTagging.Services;

namespace XMLAutoTagger.Infrastructure.Services.StateLegislation;

public sealed class LegalXmlStateExtractorResult
{
    public List<StateDocument> Records { get; init; } = [];
    public List<string> Warnings { get; init; } = [];
    public List<string> Notes { get; init; } = [];
}

/// <summary>
/// Adapter bridging LegalXml.StateLegislation's 3 golden-verified parsers
/// (STATE.1/SOA, STATE.2/SOB, STATE.4/SBL) into XMLAutoTagger's StateDocument & state.* archive.
/// </summary>
public sealed class LegalXmlStateExtractorService
{
    private readonly string _configDir;
    private readonly ILanguageDetector _languageDetector;
    private readonly IPdfLayoutReader _layoutReader;

    public LegalXmlStateExtractorService(string configDir)
    {
        _configDir = configDir;
        _languageDetector = new AutoLanguageDetector(Path.Combine(_configDir, "language-markers.json"));
        _layoutReader = new PdfPigLayoutReader(60);
    }

    public static string MapKindToTaxonomy(string kind) => kind switch
    {
        "STATEENACTMENT" => TaxonomyCodes.StateEnactment,
        "STATEAMENDING" => TaxonomyCodes.StateAmendingEnactment,
        "STATESUBSIDIARY" => TaxonomyCodes.StateSubsidiary,
        _ => throw new InvalidDataException($"Unsupported state document type: {kind}")
    };

    public async Task<LegalXmlStateExtractorResult> ExtractAsync(
        byte[] pdfBytes,
        string fileName,
        string stateCode,
        string kind,
        string language,
        byte[]? metadataBytes,
        CancellationToken ct)
    {
        if (!StateDocument.States.ContainsKey(stateCode))
            throw new InvalidDataException("Choose a valid Malaysian state.");

        var taxonomy = MapKindToTaxonomy(kind);
        var langMode = language.ToUpperInvariant() switch
        {
            "AUTO" => LanguageMode.Auto,
            "ENGLISH" => LanguageMode.English,
            "MALAY" or "MALAYSIAN" => LanguageMode.Malaysian,
            _ => throw new InvalidDataException("Choose Auto-Detect, English, or Bahasa Melayu.")
        };

        var tempDir = Path.Combine(Path.GetTempPath(), "xmlautotagger-state-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            var safePdfName = Path.GetFileName(string.IsNullOrWhiteSpace(fileName) ? "upload.pdf" : fileName);
            var pdfPath = Path.Combine(tempDir, safePdfName);
            await File.WriteAllBytesAsync(pdfPath, pdfBytes, ct);

            string? metaPath = null;
            if (metadataBytes is { Length: > 0 })
            {
                metaPath = Path.Combine(tempDir, Path.GetFileNameWithoutExtension(safePdfName) + ".meta.json");
                await File.WriteAllBytesAsync(metaPath, metadataBytes, ct);
            }

            var parser = CreateParser(taxonomy);
            var request = new ExtractionRequest
            {
                PdfPath = pdfPath,
                TaxonomyCode = taxonomy,
                LanguageMode = langMode,
                MetadataPath = metaPath,
                Metadata = metaPath == null
                    ? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["stateApplied"] = stateCode }
                    : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            };

            var res = await parser.ExtractAsync(request, progress: null, ct);
            if (res.Status == ExtractionStatus.Failed || res.Documents.Count == 0)
            {
                var detail = string.Join("\n", res.Diagnostics.Select(d => $"[{d.Code}] {d.Message}"));
                throw new InvalidDataException(string.IsNullOrWhiteSpace(res.ErrorMessage)
                    ? (string.IsNullOrWhiteSpace(detail) ? "No matching state documents were extracted." : detail)
                    : res.ErrorMessage);
            }

            var warnings = res.Diagnostics
                .Where(d => d.Severity is DiagnosticSeverity.Warning or DiagnosticSeverity.Error)
                .Select(d => d.Message)
                .Distinct()
                .ToList();
            var notes = res.Diagnostics
                .Where(d => d.Severity == DiagnosticSeverity.Info)
                .Select(d => d.Message)
                .Distinct()
                .ToList();

            var records = new List<StateDocument>(res.Documents.Count);
            foreach (var d in res.Documents)
            {
                var root = XElement.Parse(d.Xml, LoadOptions.PreserveWhitespace);
                var leg = root.Element("LEGISLATION") ?? root;
                var title = leg.Element("TITLE")?.Value?.Trim()
                    ?? leg.Element("SUBJECT")?.Value?.Trim()
                    ?? d.InstrumentNumber;
                var langStr = d.Language == DetectedLanguage.Malaysian ? "MALAY" : "ENGLISH";

                // Infer year from DocumentId (e.g. MY_BE_SOA_2024_0023 or MY_DE_SBL_2026_009)
                int? year = null;
                var ym = Regex.Match(d.DocumentId, @"_(\d{4})_");
                if (ym.Success && int.TryParse(ym.Groups[1].Value, out var parsedYear))
                    year = parsedYear;

                // Use state code from DocumentId if available, else user's selection
                var docState = stateCode;
                var sm = Regex.Match(d.DocumentId, @"^MY_([A-Z])[EM]_");
                if (sm.Success && StateDocument.States.ContainsKey(sm.Groups[1].Value))
                    docState = sm.Groups[1].Value;

                var tagged = new TaggedDocument
                {
                    FileName = d.DocumentId + ".xml",
                    Number = d.InstrumentNumber,
                    Title = title,
                    Xml = d.Xml
                };
                records.Add(new StateDocument(tagged, leg, docState, kind, langStr, year));
            }

            return new LegalXmlStateExtractorResult
            {
                Records = records,
                Warnings = warnings,
                Notes = notes
            };
        }
        finally
        {
            try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    private IDocumentParser CreateParser(string taxonomyCode) => taxonomyCode switch
    {
        TaxonomyCodes.StateEnactment => new StateEnactmentParser(
            RulesLoader.Load<StateEnactmentRules>(Path.Combine(_configDir, "state-enactment.rules.json")),
            _languageDetector, _layoutReader),
        TaxonomyCodes.StateAmendingEnactment => new StateEnactmentAmendmentParser(
            RulesLoader.Load<StateEnactmentAmendmentRules>(Path.Combine(_configDir, "state-enactment-amendment.rules.json")),
            _languageDetector, _layoutReader),
        TaxonomyCodes.StateSubsidiary => new StateSubsidiaryParser(
            RulesLoader.Load<StateSubsidiaryRules>(Path.Combine(_configDir, "state-subsidiary.rules.json")),
            _languageDetector, _layoutReader),
        _ => throw new InvalidDataException($"Unsupported taxonomy code: {taxonomyCode}")
    };
}
