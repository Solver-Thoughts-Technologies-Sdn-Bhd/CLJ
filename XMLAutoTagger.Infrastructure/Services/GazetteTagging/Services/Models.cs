namespace XMLAutoTagger.Infrastructure.Services.GazetteTagging.Services
{
    /// <summary>One physical text line of a PDF page with its geometry.</summary>
    public class PdfLineStructure
    {
        public string Text { get; set; } = string.Empty;
        public double MaxY { get; set; }
        public double MinY { get; set; }
        public double MinX { get; set; }
        public double MaxX { get; set; }
        public double Baseline { get; set; }
        public double AverageFontSize { get; set; }
        public int PageNumber { get; set; }
        public double PageTypicalSpacing { get; set; }
        public double PageRightEdge { get; set; }

        /// <summary>True when the line starts a section ("2. The Civil List ...").</summary>
        public bool IsSectionStart { get; set; }

        /// <summary>True for lines in the top/bottom 7% of pages after page 1 (running headers/footers).</summary>
        public bool InMargin { get; set; }
    }

    /// <summary>One generated XML file.</summary>
    public class TaggedDocument
    {
        public string Number { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string FileName { get; set; } = string.Empty;
        public string Xml { get; set; } = string.Empty;
        public List<string> Warnings { get; } = new();
    }

    /// <summary>Everything generated from one uploaded PDF.</summary>
    public class PdfTaggingResult
    {
        public List<TaggedDocument> Documents { get; } = new();
        public List<string> Notes { get; } = new();

        /// <summary>Every text line read from the PDF ("p3 | text"), for diagnostics.</summary>
        public List<string> ExtractedLines { get; } = new();

        /// <summary>The kind of file the user selected.</summary>
        public DocumentKind? Kind { get; set; }

        /// <summary>The selected type's validation rules failed: nothing was converted.</summary>
        public List<string> ValidationErrors { get; } = new();

        /// <summary>Validation findings that do not stop the conversion.</summary>
        public List<string> ValidationWarnings { get; } = new();

        public bool IsValid => ValidationErrors.Count == 0;
    }

    public enum DocLanguage
    {
        English,
        Malay,
        Auto
    }

    public interface IPdfTaggingService
    {
        /// <summary>Reads the PDF with the parser of the selected <paramref name="kind"/>: validate first, then convert.</summary>
        PdfTaggingResult GenerateTaggedXml(Stream pdfStream, DocumentKind kind, DocLanguage language = DocLanguage.English);
    }
}
