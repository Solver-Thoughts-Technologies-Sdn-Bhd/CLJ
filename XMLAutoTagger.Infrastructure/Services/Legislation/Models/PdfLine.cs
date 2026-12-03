using System.Text;
using XMLAutoTagger.Infrastructure.Services.Legislation.Parsing;

namespace XMLAutoTagger.Infrastructure.Services.Legislation.Models;

public sealed record PdfWord(string Text, double Left, double Right, bool Italic, bool Bold);

/// <summary>One visual line of text with position and font information.</summary>
public sealed class PdfLine
{
    public int Page { get; init; }
    public double PageWidth { get; init; }
    public double PageHeight { get; init; }
    public double Left { get; init; }
    public double Right { get; init; }
    public double Top { get; init; }
    public double Bottom { get; init; }
    public double GapBefore { get; set; }
    public IReadOnlyList<PdfWord> Words { get; init; } = Array.Empty<PdfWord>();

    public string Text => TextFrom(0);
    public string TextFrom(int skipWords) => string.Join(" ", Words.Skip(skipWords).Select(w => w.Text));
    public bool AllItalic => Words.Count > 0 && Words.All(w => w.Italic);
    public bool AllBold => Words.Count > 0 && Words.All(w => w.Bold);
    public bool InMarginZone(double zone) => Top >= PageHeight * (1 - zone) || Bottom <= PageHeight * zone;
    public string Html => HtmlFrom(0);

    /// <summary>Escaped inline markup with &lt;i&gt; runs; em dash becomes literal "&amp;mdash;" text like the reference XML.</summary>
    public string HtmlFrom(int skipWords)
    {
        var sb = new StringBuilder();
        bool open = false, first = true;
        foreach (var w in Words.Skip(skipWords))
        {
            bool transition = w.Italic != open;
            if (!first)
            {
                if (transition && open) { sb.Append("</i> "); open = false; }
                else if (transition) { sb.Append(" <i>"); open = true; }
                else sb.Append(' ');
            }
            else if (w.Italic) { sb.Append("<i>"); open = true; }
            sb.Append(Normalizer.EscapeHtml(w.Text));
            first = false;
        }
        if (open) sb.Append("</i>");
        return sb.ToString();
    }
}
