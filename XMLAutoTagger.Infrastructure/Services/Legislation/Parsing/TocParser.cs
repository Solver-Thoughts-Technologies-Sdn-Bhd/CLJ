using System.Text.RegularExpressions;
using XMLAutoTagger.Infrastructure.Services.Legislation.Models;

namespace XMLAutoTagger.Infrastructure.Services.Legislation.Parsing;

/// <summary>
/// Parses "ARRANGEMENT OF SECTIONS". It is the ground truth for hierarchy, section titles and sub-headings,
/// which are otherwise ambiguous in the body text (shoulder notes vs. group headings).
/// </summary>
public static class TocParser
{
    private static readonly Regex Div = new(@"^Division\s+[IVX]+\s*—", RegexOptions.Compiled);
    private static readonly Regex Part = new(@"^Part\s+[A-Za-z\-]+(\s*\([A-Za-z]\))?\s*[—:]", RegexOptions.Compiled);
    private static readonly Regex Chap = new(@"^Chapter\s+\d+\s*—", RegexOptions.Compiled);
    private static readonly HashSet<string> Skip = new(StringComparer.OrdinalIgnoreCase)
        { "Section", "LAWS OF MALAYSIA", "Act 828", "NATIONAL LAND CODE", "ARRANGEMENT OF SECTIONS" };

    public static List<TocItem> Parse(List<PdfLine> lines, ConversionOptions o, List<string> warn)
    {
        var content = lines.Where(l => !Skip.Contains(l.Text.Trim())).ToList();
        var items = new List<TocItem>();
        if (content.Count == 0) { warn.Add("TOC is empty."); return items; }

        double maxRight = content.Max(l => l.Right), minLeft = content.Min(l => l.Left);
        double wrapAt = minLeft + o.TocWrapRatio * (maxRight - minLeft);

        TocItem? cur = null; PdfLine? prev = null; int lastNum = 0;
        void Commit()
        {
            if (cur == null) return;
            cur.Text = Regex.Replace(string.Join(" ", cur.Parts.Select(p => p.Line.TextFrom(p.Skip))), @"\s*—\s*", "—").Trim();
            cur.Html = Normalizer.JoinHtml(cur.Parts.Select(p => p.Line.HtmlFrom(p.Skip))).Trim();
            items.Add(cur); cur = null;
        }

        foreach (var l in content)
        {
            var t = l.Text.Trim();
            if (DocumentSplitter.TryScheduleHead(t, out var schedWord, out _))
            { Commit(); prev = null; if (schedWord == "sixteenth") break; continue; }

            TocItem? start = null; int skip = 0;
            if (Div.IsMatch(t)) start = new TocItem { Kind = TocKind.Division };
            else if (Part.IsMatch(t)) start = new TocItem { Kind = TocKind.Part };
            else if (Chap.IsMatch(t)) start = new TocItem { Kind = TocKind.Chapter };
            else if (SectionToken.TryParse(l, out _, out var used, out var num))
            {
                int n = SectionToken.NumericPart(num);
                if (n >= lastNum && n <= lastNum + 40)
                {
                    start = new TocItem { Kind = TocKind.Section, Number = num };
                    skip = used; lastNum = n;
                }
            }

            if (start != null) { Commit(); cur = start; cur.Parts.Add((l, skip)); }
            else if (cur != null && prev != null && prev.Right >= wrapAt) cur.Parts.Add((l, 0));
            else { Commit(); cur = new TocItem { Kind = TocKind.Heading }; cur.Parts.Add((l, 0)); }
            prev = l;
        }
        Commit();
        return items;
    }
}
