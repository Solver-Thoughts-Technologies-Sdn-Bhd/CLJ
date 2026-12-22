namespace LegalXml.Contracts;

/// <summary>One output XML produced by a parser run.</summary>
public sealed class ExtractedDocument
{
    /// <summary>Document identifier, e.g. MY_BE_SOA_2024_0023 (also used as XML root element).</summary>
    public required string DocumentId { get; init; }

    /// <summary>Detected/overridden language written into the LANGUAGE element.</summary>
    public required DetectedLanguage Language { get; init; }

    /// <summary>Source instrument number this document was extracted from, e.g. "Enactment 23".</summary>
    public required string InstrumentNumber { get; init; }

    /// <summary>Page range (1-based, inclusive) of the source instrument inside the PDF.</summary>
    public required (int First, int Last) SourcePages { get; init; }

    /// <summary>The complete XML document, byte-identical to the golden output on success.</summary>
    public required string Xml { get; init; }
}

/// <summary>Outcome of an extraction run: outputs, diagnostics and terminal status.</summary>
public sealed class ExtractionResult
{
    public required ExtractionStatus Status { get; init; }

    public IReadOnlyList<ExtractedDocument> Documents { get; init; } = [];

    public IReadOnlyList<ExtractionDiagnostic> Diagnostics { get; init; } = [];

    /// <summary>True when at least one document was produced (partial success allowed).</summary>
    public bool HasOutput => Documents.Count > 0;

    /// <summary>Failure reason when <see cref="Status"/> is <see cref="ExtractionStatus.Failed"/>.</summary>
    public string? ErrorMessage { get; init; }

    public static ExtractionResult Failed(string message, params ExtractionDiagnostic[] diagnostics) => new()
    {
        Status = ExtractionStatus.Failed,
        ErrorMessage = message,
        Diagnostics = diagnostics,
    };
}
