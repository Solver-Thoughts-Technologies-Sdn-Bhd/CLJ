namespace LegalXml.Contracts;

/// <summary>Language selection: auto-detect or explicit manual override.</summary>
public enum LanguageMode
{
    /// <summary>Detect English / Bahasa Malaysia automatically from the document text.</summary>
    Auto = 0,

    /// <summary>Force English output.</summary>
    English = 1,

    /// <summary>Force Bahasa Malaysia output.</summary>
    Malaysian = 2,
}

/// <summary>
/// Input for a single extraction run. The PDF itself carries the legal text;
/// <see cref="Metadata"/> carries intake-side facts that cannot be derived from
/// the page (document ids, principal-act cross references, state codes ...).
/// </summary>
public sealed class ExtractionRequest
{
    public required string PdfPath { get; init; }

    /// <summary>Taxonomy code selected in the dropdown (STATE.1 / STATE.2 / STATE.4).</summary>
    public required string TaxonomyCode { get; init; }

    /// <summary>Auto language detection with manual override support.</summary>
    public LanguageMode LanguageMode { get; init; } = LanguageMode.Auto;

    /// <summary>
    /// Intake metadata. Recognised keys (all optional):
    /// documentId, stateApplied, principalActDfn, principalActNo, principalActTitle,
    /// websiteList, type, subject, category.
    /// Variant-specific overrides use the composite key "{number}|{LANGUAGE}".
    /// </summary>
    public IReadOnlyDictionary<string, string> Metadata { get; init; }
        = new Dictionary<string, string>();

    /// <summary>Optional path of a JSON sidecar with the same metadata (loaded when Metadata is empty).</summary>
    public string? MetadataPath { get; init; }
}
