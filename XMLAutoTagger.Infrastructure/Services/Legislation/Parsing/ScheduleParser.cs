using System.Text.RegularExpressions;
using System.Xml.Linq;
using XMLAutoTagger.Infrastructure.Services.Legislation.Models;

namespace XMLAutoTagger.Infrastructure.Services.Legislation.Parsing;

public sealed class ScheduleBlock
{
    public int Ordinal { get; set; }                  // 1..16
    public string OrdinalWord { get; set; } = "";     // "first"
    public string No { get; set; } = "";              // FIRST SCHEDULE
    public string? Reference { get; set; }
    public string? Title { get; set; }
    public bool Repealed { get; set; }
    public string? RepealedText { get; set; }
    public List<XElement> Body { get; } = new();
    public List<XElement> FormLinks { get; } = new();
}

public static class ScheduleParser
{
    private static readonly string[] Ord = { "first","second","third","fourth","fifth","sixth","seventh","eighth","ninth","tenth","eleventh","twelfth","thirteenth","fourteenth","fifteenth","sixteenth" };
    private static readonly Regex FormLine = new(@"^Form\s+([0-9A-Za-z()]+)$", RegexOptions.Compiled);
    private static readonly Regex FormJunk = new(@"^(Page:|Date:|\*+ID:|\*CRDT/CIDT|\[Bar Code\]|National Land Code)$", RegexOptions.Compiled);

    public static string OrdinalSuffix(int n) => n switch { 1 => "1st", 2 => "2nd", 3 => "3rd", _ => n + "th" };

    public static List<ScheduleBlock> Parse(List<PdfLine> lines, LegislationMetadata meta, ConversionOptions o, List<string> warn)
    {
        var result = new List<ScheduleBlock>();
        var idx = new List<int>();
        for (int i = 0; i < lines.Count; i++) if (DocumentSplitter.TryScheduleHead(lines[i].Text.Trim(), out _, out _)) idx.Add(i);

        for (int s = 0; s < idx.Count; s++)
        {
            int start = idx[s], end = s + 1 < idx.Count ? idx[s + 1] : lines.Count;
            DocumentSplitter.TryScheduleHead(lines[start].Text.Trim(), out var word, out var suffix);
            int ord = Array.IndexOf(Ord, word) + 1;
            var blk = new ScheduleBlock { Ordinal = ord, OrdinalWord = word };
            blk.No = word.ToUpperInvariant() + " SCHEDULE" + (suffix.Length > 0 ? "—" + suffix : "");

            int i = start + 1;
            if (i < end && lines[i].Text.TrimStart().StartsWith("(Repealed"))
            {
                blk.Repealed = true; blk.RepealedText = lines[i].Text.Trim().TrimEnd('.');
                blk.No += " (Repealed)"; result.Add(blk); continue;
            }
            if (i < end && lines[i].Text.TrimStart().StartsWith("[")) { blk.Reference = lines[i].Text.Trim(); i++; }
            var title = new List<string>();
            while (i < end && IsUpper(lines[i].Text) && !FormLine.IsMatch(lines[i].Text.Trim())) { title.Add(lines[i].Text.Trim()); i++; }
            if (title.Count > 0) blk.Title = string.Join(" ", title);

            // split content / forms
            int formStart = end;
            for (int k = i; k < end; k++)
                if (FormLine.IsMatch(lines[k].Text.Trim())) { formStart = k; break; }
            var contentEnd = formStart;
            while (contentEnd > i && FormJunk.IsMatch(lines[contentEnd - 1].Text.Trim())) contentEnd--;
            var content = lines.Skip(i).Take(contentEnd - i).Select(l => new BodyLine { Line = l }).ToList();

            if (ord == 4) blk.Body.Add(TwoColumnTable(content));
            else blk.Body.AddRange(BlockBuilder.Build(content, BuildMode.Schedule, true, o));

            var seen = new HashSet<string>();
            for (int k = formStart; k < end; k++)
            {
                var m = FormLine.Match(lines[k].Text.Trim());
                if (!m.Success) continue;
                if (k + 1 < end && Regex.IsMatch(lines[k + 1].Text.Trim(), @"^\((Repealed|Nil|Deleted)")) continue;
                var id = m.Groups[1].Value;
                bool italicE = ord == 16 && id.Length > 1 && id.EndsWith("e");
                var fid = italicE ? id[..^1].ToUpperInvariant() + "e" : id.ToUpperInvariant();
                if (!seen.Add(fid)) continue;
                var href = $"legislation/{meta.DocumentId}_{OrdinalSuffix(ord)}SCHEDULE_FORM{fid}.pdf";
                var a = new XElement("a", new XAttribute("href", href), "Form ");
                if (italicE) { a.Add(id[..^1].ToUpperInvariant()); a.Add(new XElement("i", "e")); } else a.Add(id.ToUpperInvariant());
                blk.FormLinks.Add(new XElement("p", a));
            }
            result.Add(blk);
        }
        return result;
    }

    private static bool IsUpper(string s) => s.Any(char.IsLetter) && !s.Any(char.IsLower);

    private static XElement TwoColumnTable(List<BodyLine> lines)
    {
        var tbl = new XElement("table", new XAttribute("align", "center"), new XAttribute("width", "384"),
            new XAttribute("cellpadding", "0"), new XAttribute("cellspacing", "0"),
            new XElement("col", new XAttribute("width", "192")), new XElement("col", new XAttribute("width", "192")));
        if (lines.Count == 0) return tbl;
        double mid = (lines.Min(l => l.Line.Left) + lines.Max(l => l.Line.Right)) / 2;
        foreach (var l in lines)
        {
            var left = l.Line.Words.Where(w => w.Left < mid).ToList();
            var right = l.Line.Words.Where(w => w.Left >= mid).ToList();
            XElement Cell(List<PdfWord> ws) => new("td", new XAttribute("width", "192"), new XAttribute("style", "border: none; padding: 0in"),
                new XElement("p", Inline.Nodes(new PdfLine { Words = ws }.Html)));
            tbl.Add(new XElement("tr", new XAttribute("valign", "top"), Cell(left), Cell(right)));
        }
        return tbl;
    }
}
