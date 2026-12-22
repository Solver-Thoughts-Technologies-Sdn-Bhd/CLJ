using LegalXml.Contracts;
using LegalXml.Infrastructure.Configuration;
using LegalXml.Infrastructure.Language;
using LegalXml.Infrastructure.Text;
using LegalXml.Parsers.StateEnactment;
using LegalXml.Parsers.StateEnactmentAmendment;
using LegalXml.Parsers.StateSubsidiary;

namespace LegalXml.Web.Services;

/// <summary>Builds the configured parser for an upload and runs one extraction.</summary>
public sealed class ExtractionRunner
{
    private readonly string _assetRoot;
    private readonly ILanguageDetector _languageDetector;
    private readonly IPdfLayoutReader _layoutReader;

    public ExtractionRunner(IWebHostEnvironment environment)
    {
        _assetRoot = FindAssetRoot(environment.ContentRootPath, AppContext.BaseDirectory);
        _languageDetector = new AutoLanguageDetector(Path.Combine(_assetRoot, "config", "language-markers.json"));
        _layoutReader = new PdfPigLayoutReader(60);
    }

    public static IReadOnlyList<(string Code, string Name, string Description)> Taxonomies { get; } =
    [
        (TaxonomyCodes.StateEnactment, "State Enactment", "Principal state legislation"),
        (TaxonomyCodes.StateAmendingEnactment, "Amending Enactment", "State legislation that amends an existing enactment"),
        (TaxonomyCodes.StateSubsidiary, "Subsidiary Legislation", "By-laws, regulations and P.U. instruments"),
    ];

    public string? FindBundledSamplePdfPath(string sampleFileName)
    {
        var leaf = Path.GetFileName(sampleFileName);
        if (string.IsNullOrWhiteSpace(leaf) || !string.Equals(Path.GetExtension(leaf), ".pdf", StringComparison.OrdinalIgnoreCase))
            return null;
        var candidate = Path.Combine(_assetRoot, "samples", "pdf", leaf);
        return File.Exists(candidate) ? candidate : null;
    }

    public string? FindBundledMetadataPath(string uploadedFileName)
    {
        var leaf = Path.GetFileNameWithoutExtension(uploadedFileName);
        if (string.IsNullOrWhiteSpace(leaf)) return null;
        var candidate = Path.Combine(_assetRoot, "samples", "metadata", leaf + ".meta.json");
        return File.Exists(candidate) ? candidate : null;
    }

    public string? FindBundledMetadataName(string uploadedFileName) =>
        FindBundledMetadataPath(uploadedFileName) is { } path ? Path.GetFileName(path) : null;

    public async Task<ExtractionResult> ExtractAsync(
        string pdfPath,
        string taxonomyCode,
        LanguageMode languageMode,
        string? metadataPath,
        IProgress<ExtractionProgress>? progress,
        CancellationToken cancellationToken)
    {
        var parser = CreateParser(taxonomyCode);
        var request = new ExtractionRequest
        {
            PdfPath = pdfPath,
            TaxonomyCode = taxonomyCode,
            LanguageMode = languageMode,
            MetadataPath = metadataPath,
        };

        return await parser.ExtractAsync(request, progress, cancellationToken);
    }

    private IDocumentParser CreateParser(string taxonomyCode)
    {
        if (taxonomyCode == TaxonomyCodes.StateEnactment)
        {
            var path = Path.Combine(_assetRoot, "config", "state-enactment.rules.json");
            return new StateEnactmentParser(RulesLoader.Load<StateEnactmentRules>(path), _languageDetector, _layoutReader);
        }

        if (taxonomyCode == TaxonomyCodes.StateAmendingEnactment)
        {
            var path = Path.Combine(_assetRoot, "config", "state-enactment-amendment.rules.json");
            return new StateEnactmentAmendmentParser(RulesLoader.Load<StateEnactmentAmendmentRules>(path), _languageDetector, _layoutReader);
        }

        if (taxonomyCode == TaxonomyCodes.StateSubsidiary)
        {
            var path = Path.Combine(_assetRoot, "config", "state-subsidiary.rules.json");
            return new StateSubsidiaryParser(RulesLoader.Load<StateSubsidiaryRules>(path), _languageDetector, _layoutReader);
        }

        throw new ArgumentException($"Unsupported taxonomy code: {taxonomyCode}", nameof(taxonomyCode));
    }

    private static string FindAssetRoot(params string[] starts)
    {
        foreach (var start in starts)
        {
            var current = new DirectoryInfo(Path.GetFullPath(start));
            while (current is not null)
            {
                if (File.Exists(Path.Combine(current.FullName, "config", "language-markers.json")))
                    return current.FullName;
                current = current.Parent;
            }
        }

        throw new DirectoryNotFoundException("LegalXML configuration assets were not found. Ensure the config folder is deployed beside the application.");
    }
}
