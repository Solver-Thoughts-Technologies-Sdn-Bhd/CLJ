using System.Xml.Linq;

namespace XMLAutoTagger.Infrastructure.Services.Legislation.Models;

public enum TocKind { Division, Part, Chapter, Heading, Section }

public sealed class TocItem
{
    public TocKind Kind { get; set; }
    public string Number { get; set; } = "";
    public string Text { get; set; } = "";
    public string Html { get; set; } = "";
    public SectionNode? Node { get; set; }
    public List<(PdfLine Line, int Skip)> Parts { get; } = new();
}

public enum StructKind { Division, Part, Chapter, Heading }

/// <summary>PART / SUBPART / SUBSUBPART / SUBSUBSUBPART in the target XML.</summary>
public sealed class StructNode
{
    public StructKind Kind { get; set; }
    public string? Title { get; set; }
    public List<object> Children { get; } = new();   // StructNode | SectionNode
}

public sealed class BodyLine
{
    public PdfLine Line { get; init; } = null!;
    public int Skip { get; init; }
    public string Text => Line.TextFrom(Skip);
    public string Html => Line.HtmlFrom(Skip);
}

public sealed class SectionNode
{
    public string Number { get; set; } = "";
    public string DisplayNumber { get; set; } = "";
    public string Title { get; set; } = "";
    public string TitleHtml { get; set; } = "";
    public List<BodyLine> Lines { get; } = new();
    public List<string> Footnotes { get; } = new();
    public List<XElement> Body { get; } = new();
    public List<NoteEntry> Notes { get; } = new();
}

public enum NoteRowKind { Text, Citation }

public sealed class NoteRow
{
    public NoteRowKind Kind { get; set; }
    public double Indent { get; set; } = 0.5;
    public List<string> Html { get; } = new();
}

public sealed class NoteEntry
{
    public string Ref { get; set; } = "";
    public List<NoteRow> Rows { get; } = new();
}

public sealed record ConversionStats(int Pages, int Sections, int Notes, int Schedules, int Warnings);
public sealed record ConversionResult(System.Xml.Linq.XDocument Xml, IReadOnlyList<string> Warnings, ConversionStats Stats);
