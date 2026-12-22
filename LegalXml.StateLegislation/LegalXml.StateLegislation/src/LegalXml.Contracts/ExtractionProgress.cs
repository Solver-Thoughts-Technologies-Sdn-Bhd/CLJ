namespace LegalXml.Contracts;

/// <summary>Terminal/running state of an extraction run.</summary>
public enum ExtractionStatus
{
    Pending,
    Running,
    /// <summary>All outputs produced, no error-severity diagnostics.</summary>
    Completed,
    /// <summary>At least one output produced, but some blocks failed or were flagged for review.</summary>
    CompletedWithWarnings,
    /// <summary>Pipeline aborted; no usable output.</summary>
    Failed,
}

/// <summary>
/// Progress snapshot shaped after the UI progress card: percent, named step,
/// status word, elapsed seconds and an optional free-text detail line.
/// </summary>
public sealed record ExtractionProgress(
    int Percent,
    int StepIndex,
    string StepName,
    string Status,
    string? Detail = null,
    double? ElapsedSeconds = null)
{
    /// <summary>The four pipeline steps shown in the extraction progress card.</summary>
    public static readonly string[] DefaultSteps =
    [
        "1. Document Ingestion & Validation",
        "2. Text & Character Stream Recognition",
        "3. Structure & Layout Analysis",
        "4. XML Compilation & Output Packaging",
    ];
}
