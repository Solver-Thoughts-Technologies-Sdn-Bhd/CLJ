namespace LegalXml.Contracts;

public enum DiagnosticSeverity
{
    Info,
    Warning,
    Error,
}

/// <summary>
/// A non-fatal finding emitted while extracting. Diagnostics never travel inside
/// the produced XML (golden outputs must stay byte-clean); they are returned on
/// <see cref="ExtractionResult.Diagnostics"/>.
/// </summary>
public sealed record ExtractionDiagnostic(
    string Code,
    DiagnosticSeverity Severity,
    string Message,
    int? PageNumber = null,
    string? Context = null)
{
    /// <summary>Generic extraction diagnostic (e.g. a required section was not found).</summary>
    public const string ExtractionDiagnosticCode = "Extraction.Diagnostic";

    /// <summary>Borderless / low-confidence table detected - best effort extraction emitted.</summary>
    public const string LayoutFidelityReview = "LAYOUT_FIDELITY_REVIEW";

    /// <summary>Ruled grid with no extractable text - empty-cell placeholder emitted.</summary>
    public const string TableWithoutText = "TABLE_WITHOUT_TEXT";

    /// <summary>
    /// Schedule geometry/typography could not be fully reproduced. Also used with
    /// Context="continuation" when a logical table/schedule continues from a
    /// previous page (page-spanning tables are never fragmented).
    /// </summary>
    public const string ScheduleLayoutReview = "SCHEDULE_LAYOUT_REVIEW";
}
