using XMLAutoTagger.Infrastructure.Services.GazetteTagging.Services;

namespace XMLAutoTagger.Infrastructure.Services.GazetteTagging.Parsers
{
    /// <summary>Outcome of the "is this really a PU(A) file?" check that runs BEFORE anything is converted.</summary>
    public sealed class ValidationResult
    {
        /// <summary>Problems that stop the conversion (wrong document type, missing language version ...).</summary>
        public List<string> Errors { get; } = new();

        /// <summary>Things worth a look that do not stop the conversion.</summary>
        public List<string> Warnings { get; } = new();

        public bool IsValid => Errors.Count == 0;
    }

    /// <summary>
    /// One parser per <see cref="DocumentKind"/>, each in its own file (Parsers/PuaParser.cs, PubParser.cs ...).
    /// The user's selection picks the parser; the parser's own rules validate the file and then produce the XML.
    /// Parsers are discovered automatically (see Program.cs) - a new parser class needs no other registration.
    /// </summary>
    public interface IDocumentParser
    {
        DocumentKind Kind { get; }

        /// <summary>False for placeholders whose parser has not been written yet.</summary>
        bool IsImplemented { get; }

        /// <summary>Validation rules of this kind of document, applied to the lines read from the PDF.</summary>
        ValidationResult Validate(List<PdfLineStructure> lines, DocLanguage language);

        /// <summary>Applies the extraction rules and adds the generated XML documents to <paramref name="result"/>.</summary>
        void Parse(List<PdfLineStructure> lines, PdfTaggingResult result, DocLanguage language);
    }

    /// <summary>Base for kinds whose parser has not been created yet - they appear in the list but refuse to run.</summary>
    public abstract class NotImplementedParserBase : IDocumentParser
    {
        public abstract DocumentKind Kind { get; }

        public bool IsImplemented => false;

        public ValidationResult Validate(List<PdfLineStructure> lines, DocLanguage language)
        {
            var result = new ValidationResult();
            result.Errors.Add($"The parser for '{DocumentCatalog.Get(Kind).Label}' has not been created yet.");
            return result;
        }

        public void Parse(List<PdfLineStructure> lines, PdfTaggingResult result, DocLanguage language) =>
            throw new NotSupportedException($"The parser for '{DocumentCatalog.Get(Kind).Label}' has not been created yet.");
    }

    /// <summary>Looks up the parser for the user's selection.</summary>
    public sealed class DocumentParserFactory
    {
        private readonly Dictionary<DocumentKind, IDocumentParser> _parsers = new();

        public DocumentParserFactory(IEnumerable<IDocumentParser> parsers)
        {
            foreach (var parser in parsers)
            {
                if (!_parsers.TryAdd(parser.Kind, parser))
                    throw new InvalidOperationException($"Two parsers are registered for '{parser.Kind}'.");
            }
        }

        public IDocumentParser Get(DocumentKind kind) =>
            _parsers.TryGetValue(kind, out var parser)
                ? parser
                : throw new NotSupportedException($"No parser class exists for '{kind}'. Create one in Parsers/ implementing IDocumentParser.");

        public bool IsImplemented(DocumentKind kind) => _parsers.TryGetValue(kind, out var p) && p.IsImplemented;
    }
}
