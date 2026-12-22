namespace LegalXml.Contracts;

/// <summary>Base type for every fatal extraction failure.</summary>
public class DocumentExtractionException : Exception
{
    /// <summary>Machine readable error code (e.g. "Extraction.PdfAccess").</summary>
    public string Code { get; }

    /// <summary>1-based page the failure relates to, when known.</summary>
    public int? PageNumber { get; }

    public DocumentExtractionException(string code, string message, int? pageNumber = null, Exception? inner = null)
        : base(message, inner)
    {
        Code = code;
        PageNumber = pageNumber;
    }
}

/// <summary>The PDF could not be opened, decrypted or read.</summary>
public sealed class PdfAccessException : DocumentExtractionException
{
    public PdfAccessException(string message, Exception? inner = null)
        : base("Extraction.PdfAccess", message, null, inner) { }
}

/// <summary>A parser rules file is missing, unreadable or violates the schema.</summary>
public sealed class RulesConfigurationException : DocumentExtractionException
{
    public RulesConfigurationException(string message, Exception? inner = null)
        : base("Extraction.RulesConfiguration", message, null, inner) { }
}

/// <summary>Language could not be determined and no manual override was supplied.</summary>
public sealed class LanguageDetectionException : DocumentExtractionException
{
    public LanguageDetectionException(string message, int? pageNumber = null)
        : base("Extraction.LanguageDetection", message, pageNumber) { }
}

/// <summary>
/// A structure block (section, schedule, table ...) could not be mapped.
/// Recoverable: parsers convert these into <see cref="ExtractionDiagnostic"/> entries
/// and continue so partial output is still returned.
/// </summary>
public class StructureExtractionException : DocumentExtractionException
{
    public StructureExtractionException(string message, int? pageNumber = null, string? context = null, Exception? inner = null)
        : base("Extraction.Structure", message, pageNumber, inner)
    {
        Context = context;
    }

    public string? Context { get; }
}

/// <summary>The final XML could not be serialised.</summary>
public sealed class XmlCompilationException : DocumentExtractionException
{
    public XmlCompilationException(string message, Exception? inner = null)
        : base("Extraction.XmlCompilation", message, null, inner) { }
}
