using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using XMLAutoTagger.Infrastructure.Services.Legislation.Models;

namespace XMLAutoTagger.Infrastructure.Services.Legislation.Parsing;

/// <summary>
/// "LIST OF AMENDMENTS" table (3 columns: left-aligned | left-aligned | centred).
/// Column membership is derived from the table geometry, NOT from the header words
/// (the headers are centred over their columns, so their left edges are not column edges).
/// </summary>
public static class AmendmentListParser
{
    public static XElement Parse(List<PdfLine> lines, List<string> warn)
    {
        var el = new XElement("LISTOFAMENDMENTS");
        var hdr = lines.FirstOrDefault(l => l.Text.Contains("Amending law") && l.Text.Contains("In force"));
        if (hdr == null) { warn.Add("Amendment table header not found."); return el; }

        var data = lines.Where(l => !IsNoise(l)).ToList();
        if (data.Count == 0) { warn.Add("Amendment table has no rows."); return el; }

        double L = data.Min(l => l.Left), R = data.Max(l => l.Right), span = Math.Max(1, R - L);
        double b2 = L + 0.28 * span;                         // col 1 text ends before this, col 2 text starts after it
        double gapMin = 0.025 * data[0].PageWidth;           // a gap wider than this separates cells
        var hw = hdr.Words;
        double c3Center = hw.Count >= 3 ? (hw[^3].Left + hw[^1].Right) / 2 : L + 0.85 * span;   // "In force from" is centred over col 3

        var rows = new List<(string a, List<string> b, List<string> c)>();
        foreach (var l in data)
        {
            string a = "", b = "", c = "";
            foreach (var cell in Cells(l.Words, b2, gapMin))
            {
                var text = string.Join(" ", cell.Select(w => w.Text));
                double left = cell[0].Left, center = (left + cell[^1].Right) / 2;
                if (Math.Abs(center - c3Center) <= 0.11 * span && left > L + 0.55 * span) c = Join(c, text);
                else if (left < L + 0.15 * span) a = Join(a, text);
                else b = Join(b, text);
            }

            if (a.Length > 0 && Regex.IsMatch(a, @"^(P\.U\.|Act)")) rows.Add((a, new(), new()));
            else if (rows.Count == 0) continue;
            else if (a.Length > 0) rows[^1] = (rows[^1].a + " " + a, rows[^1].b, rows[^1].c);
            if (b.Length > 0) rows[^1].b.Add(b);
            if (c.Length > 0) rows[^1].c.Add(c);
        }

        XElement Td(int w, string align, params object[] content) =>
            new("td", new XAttribute("width", w), new XAttribute("style", "border: none; padding: 0pt"),
                align.Length > 0 ? new XElement("p", new XAttribute("align", align), content) : new XElement("p", content));

        var table = new XElement("table", new XAttribute("align", "center"), new XAttribute("width", "641"),
            new XAttribute("cellpadding", "0"), new XAttribute("cellspacing", "0"),
            new XElement("col", new XAttribute("width", "160")), new XElement("col", new XAttribute("width", "305")), new XElement("col", new XAttribute("width", "176")));
        table.Add(new XElement("tr", new XAttribute("valign", "top"),
            Td(160, "center", new XElement("b", "Amending law")), Td(305, "center", new XElement("b", "Short title")), Td(176, "center", new XElement("b", "In force from"))));

        foreach (var r in rows)
        {
            var date = Dates(string.Join(" ", r.c));
            object[] c3 = date.Length == 0 ? new object[] { new XElement("br") } : Br(date);
            table.Add(new XElement("tr", new XAttribute("valign", "top"),
                Td(160, "center", Normalizer.Cite(r.a)),
                Td(305, "", Regex.Replace(string.Join(" ", r.b), @"\s+", " ").Trim()),
                Td(176, "center", c3)));
        }
        el.Add(new XElement("p", new XAttribute("align", "center"), new XElement("b", "LIST OF AMENDMENTS")), table);
        return el;
    }

    private static bool IsNoise(PdfLine l)
    {
        var t = l.Text.Trim();
        return t.StartsWith("LIST OF") || t.StartsWith("LAWS OF") || t.StartsWith("Act 828") || t.StartsWith("NATIONAL LAND CODE") ||
               t.StartsWith("(Revised") || t.StartsWith("Particulars") || (t.Contains("Amending law") && t.Contains("In force"));
    }

    private static string Join(string a, string b) => a.Length == 0 ? b : a + " " + b;

    /// <summary>Split a line into cells at wide gaps, and at the col1/col2 boundary even when the gap is small.</summary>
    private static List<List<PdfWord>> Cells(IReadOnlyList<PdfWord> words, double b2, double gapMin)
    {
        var cells = new List<List<PdfWord>>();
        for (int i = 0; i < words.Count; i++)
        {
            bool split = i == 0;
            if (i > 0)
            {
                var p = words[i - 1]; var w = words[i];
                split = (w.Left - p.Right) >= gapMin || (p.Right <= b2 && w.Left >= b2);
            }
            if (split) cells.Add(new List<PdfWord>());
            cells[^1].Add(words[i]);
        }
        return cells;
    }

    private static string Dates(string s)
    {
        s = Regex.Replace(s, @"(\d{2})-(\d{2})-(\d{4})", m =>
            $"{int.Parse(m.Groups[1].Value)} {CultureInfo.InvariantCulture.DateTimeFormat.GetMonthName(int.Parse(m.Groups[2].Value))} {m.Groups[3].Value}");
        return s.Trim();
    }

    private static object[] Br(string s)
    {
        var parts = Regex.Split(s, @"(?<=,)\s+(?=\d{1,2} [A-Z][a-z]+ \d{4})");
        var list = new List<object>();
        for (int i = 0; i < parts.Length; i++)
        {
            list.Add(new XText(parts[i] + (i < parts.Length - 1 ? " " : "")));
            if (i < parts.Length - 1) list.Add(new XElement("br"));
        }
        return list.ToArray();
    }
}
