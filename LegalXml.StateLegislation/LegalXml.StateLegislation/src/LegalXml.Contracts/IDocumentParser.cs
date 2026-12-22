namespace LegalXml.Contracts;

/// <summary>
/// Root contract every document parser implements so parsers can be injected and
/// routed by taxonomy code (e.g. STATE.1, STATE.2, STATE.4).
/// </summary>
public interface IDocumentParser
{
    /// <summary>Stable parser name used for diagnostics and logging.</summary>
    string ParserName { get; }

    /// <summary>Taxonomy dropdown code this parser is wired to (STATE.1, STATE.2, STATE.4 ...).</summary>
    string TaxonomyCode { get; }

    /// <summary>Returns true when this parser handles the given taxonomy code.</summary>
    bool CanParse(string taxonomyCode);

    /// <summary>
    /// Runs the full extraction pipeline over <paramref name="request"/>.
    /// Must never throw for recoverable problems: partial results and
    /// <see cref="ExtractionDiagnostic"/> entries are returned instead.
    /// </summary>
    Task<ExtractionResult> ExtractAsync(
        ExtractionRequest request,
        IProgress<ExtractionProgress>? progress = null,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// State Legislation specific parser surface: one source PDF may yield several
/// output documents (language variants and/or split instruments).
/// </summary>
public interface IStateLegislationParser : IDocumentParser
{
    /// <summary>Level attribute written into the LEGISLATION element.</summary>
    string LegislationLevel { get; }
}
