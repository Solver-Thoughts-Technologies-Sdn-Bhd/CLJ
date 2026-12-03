using System.Text.RegularExpressions;
using System.Xml.Linq;
using XMLAutoTagger.Infrastructure.Services.Legislation.Models;

namespace XMLAutoTagger.Infrastructure.Services.Legislation.Parsing;

public sealed record FrontMatter(string Number, string Title, string GazetteDate, string InForceFromHtml, string? Subject);

public static class FrontMatterParser
{
    private const string D = @"(\d{1,2}\s+[A-Za-z]+\s+\d{4})";

    public static FrontMatter Parse(List<PdfLine> front, LegislationMetadata meta, ActMetadata act, List<string> warn)
    {
        var t = Regex.Replace(string.Join(" ", front.Select(l => l.Text)), @"(?:\s*…\s*)+", " ");
        string number = act.NumberText ?? $"{meta.Kind} {meta.Number}";
        string title = act.ShortName ?? "";

        var rev = Regex.Match(t, @"Revised up to\s+" + D);
        var gaz = Regex.Match(t, @"Gazette of this revised edition\s+" + D);
        var op = Regex.Match(t, @"pursuant to\s+(paragraph\s+[\w()]+)\s+of the\s+(Revision of Laws Act\s+\d{4})\s*\[Act\s+(\d+)\]\s+" + D);
        var fe = Regex.Match(t, @"First enacted in\s+(\d{4})\s+as\s+(Act of Parliament No\.\s*\d+\s+of\s+\d{4})");

        string gazette = gaz.Success ? gaz.Groups[1].Value + " (revised edition)" : "";
        string inforce = "";
        if (op.Success)
            inforce = $"{op.Groups[4].Value} pursuant to {op.Groups[1].Value} of the {op.Groups[2].Value} [<i>Act {op.Groups[3].Value}</i>]"
                    + (rev.Success ? $"; Revised up to {rev.Groups[1].Value}" : "")
                    + (fe.Success ? $"; First enacted in {fe.Groups[1].Value} as {fe.Groups[2].Value}" : "");
        else warn.Add("In-force-from sentence not found.");
        return new FrontMatter(number, title, gazette, inforce, act.Subject);
    }

    /// <summary>Preamble: "An Act ...", effective-date bracket (right aligned), WHEREAS clauses, enacting words.</summary>
    public static List<XElement> ParsePreamble(List<PdfLine> lines)
    {
        var res = new List<XElement>();
        var starter = new Regex(@"^(An Act\b|WHEREAS\b|AND WHEREAS\b|Now,\s+THEREFORE)");
        var cur = new List<string>();
        void Flush()
        {
            if (cur.Count == 0) return;
            var html = Normalizer.JoinHtml(cur).Replace("IT IS ENACTED", "<b>IT IS ENACTED</b>");
            res.Add(new XElement("p", Inline.Nodes(html)));
            cur.Clear();
        }
        for (int i = 0; i < lines.Count; i++)
        {
            var tx = lines[i].Text.Trim();
            if (tx.StartsWith("["))
            {
                Flush();
                var parts = new List<string>();
                for (; i < lines.Count; i++) { parts.Add(lines[i].Text.Trim()); if (lines[i].Text.TrimEnd().EndsWith("]")) break; }
                parts[0] = parts[0].TrimStart('['); parts[^1] = parts[^1].TrimEnd(']');
                var it = new XElement("i");
                for (int k = 0; k < parts.Count; k++)
                {
                    it.Add(new XText(Normalizer.Dash(parts[k]) + (k < parts.Count - 1 ? " " : "")));
                    if (k < parts.Count - 1) it.Add(new XElement("br"));
                }
                res.Add(new XElement("p", new XAttribute("align", "right"), new XText("["), it, new XText("]")));
                continue;
            }
            if (starter.IsMatch(tx)) Flush();
            cur.Add(lines[i].Html);
        }
        Flush();
        return res;
    }
}
