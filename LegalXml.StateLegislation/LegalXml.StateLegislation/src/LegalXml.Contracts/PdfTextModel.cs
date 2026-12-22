namespace LegalXml.Contracts;

/// <summary>Style of a single glyph inside a word.</summary>
public sealed record PdfLetterStyle(char Ch, bool Bold, bool Italic);

/// <summary>A positioned word extracted from the PDF text layer.</summary>
public sealed record PdfWord(
    string Text,
    double X,
    double Y,
    double Right,
    double Bottom,
    double FontSize,
    string FontName,
    bool IsBold,
    bool IsItalic,
    IReadOnlyList<PdfLetterStyle>? LetterStyles = null);

/// <summary>A visual line: words ordered left to right on a shared baseline.</summary>
public sealed class PdfLine
{
    public required double Baseline { get; init; }
    public required IReadOnlyList<PdfWord> Words { get; init; }

    public double X0 => Words.Count == 0 ? 0 : Words.Min(w => w.X);
    public double X1 => Words.Count == 0 ? 0 : Words.Max(w => w.Right);

    /// <summary>
    /// Reconstructed line text. Words are joined with a single space; runs of
    /// whitespace inside the source are collapsed by the parsers' own rules.
    /// </summary>
    public string Text => string.Join(" ", Words.Select(w => w.Text));
}

/// <summary>A ruled (or detected) straight line segment used for table reconstruction.</summary>
public sealed record PdfVectorLine(double X0, double Y0, double X1, double Y1, double Width);

/// <summary>One page of the text/layout model.</summary>
public sealed class PdfPageModel
{
    public required int Number { get; init; }
    public required double Width { get; init; }
    public required double Height { get; init; }
    public required IReadOnlyList<PdfLine> Lines { get; init; }
    public required IReadOnlyList<PdfVectorLine> VectorLines { get; init; }

    /// <summary>All text of the page, lines joined with '\n'.</summary>
    public string Text => string.Join("\n", Lines.Select(l => l.Text));
}

/// <summary>Reads a PDF into the layout model consumed by the parsers.</summary>
public interface IPdfLayoutReader
{
    IReadOnlyList<PdfPageModel> Read(string pdfPath);
}
