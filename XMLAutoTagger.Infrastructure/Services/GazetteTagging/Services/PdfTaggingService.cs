using XMLAutoTagger.Infrastructure.Services.GazetteTagging.Parsers;

namespace XMLAutoTagger.Infrastructure.Services.GazetteTagging.Services
{
    /// <summary>
    /// Reads the PDF once and hands the lines to the parser of the kind the user selected:
    /// first the parser's validation rules, then - only if they pass - its extraction rules.
    /// This class knows no document format; the parsers (Parsers/*.cs) hold all rules.
    /// </summary>
    public class PdfTaggingService : IPdfTaggingService
    {
        private readonly DocumentParserFactory _parsers;
        private readonly ITextRepairService _repair;
        public PdfTaggingService(DocumentParserFactory parsers, ITextRepairService repair)
        {
            _parsers = parsers;
            _repair = repair;
        }

        public PdfTaggingResult GenerateTaggedXml(Stream pdfStream, DocumentKind kind, DocLanguage language = DocLanguage.English)
        {
            var result = new PdfTaggingResult { Kind = kind };
            string label = DocumentCatalog.Get(kind).Label;

            IDocumentParser parser;
            try
            {
                parser = _parsers.Get(kind);
            }
            catch (NotSupportedException ex)
            {
                result.ValidationErrors.Add(ex.Message);
                return result;
            }

            // placeholder parsers: stop before reading the PDF
            if (!parser.IsImplemented)
            {
                result.ValidationErrors.Add($"The parser for '{label}' has not been created yet.");
                return result;
            }

            var lines = PdfLineReader.ExtractLines(pdfStream, _repair);
            _repair.FlushSuspectLog();

            result.ExtractedLines.AddRange(lines.Select(l => $"p{l.PageNumber} | {l.Text}" + (l.InMargin ? "   [margin]" : "")));

            if (lines.Count == 0)
            {
                result.ValidationErrors.Add("No text could be read from the PDF (is it a scanned image?).");
                return result;
            }

            // 1. validation rules of the selected type
            var validation = parser.Validate(lines, language);
            result.ValidationErrors.AddRange(validation.Errors);
            result.ValidationWarnings.AddRange(validation.Warnings);
            if (!validation.IsValid) return result;

            // 2. extraction rules of the selected type
            parser.Parse(lines, result, language);

            if (result.Documents.Count == 0 && result.ValidationErrors.Count == 0)
                result.Notes.Add($"No {language} {label} document was found in this PDF.");

            return result;
        }
    }
}
