using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace XMLAutoTagger.Infrastructure.Services.Legislation.Services;

/// <summary>Compares generated XML with a reference XML (section list, titles, normalised text) to measure parser accuracy.</summary>
public static class StructuralDiff
{
    public sealed record Report(int RefSections, int GenSections, int MissingInGenerated, int ExtraInGenerated,
                                int TitleMismatches, int TextMismatches, List<string> Details);

    public static Report Compare(XDocument generated, XDocument reference)
    {
        var g = Index(generated); var r = Index(reference);
        var details = new List<string>();
        int titleBad = 0, textBad = 0;
        foreach (var (k, rv) in r)
        {
            if (!g.TryGetValue(k, out var gv)) { details.Add($"MISSING {k}"); continue; }
            if (Norm(rv.Title) != Norm(gv.Title)) { titleBad++; details.Add($"TITLE {k}: '{rv.Title}' vs '{gv.Title}'"); }
            if (Norm(rv.Text) != Norm(gv.Text)) { textBad++; details.Add($"TEXT  {k}: ref {rv.Text.Length} chars, gen {gv.Text.Length} chars"); }
        }
        foreach (var k in g.Keys.Except(r.Keys)) details.Add($"EXTRA {k}");
        return new Report(r.Count, g.Count, r.Keys.Except(g.Keys).Count(), g.Keys.Except(r.Keys).Count(), titleBad, textBad, details);
    }

    private static Dictionary<string, (string Title, string Text)> Index(XDocument d)
    {
        var res = new Dictionary<string, (string, string)>();
        foreach (var s in d.Descendants("SECTION"))
        {
            var no = s.Descendants("SNO").FirstOrDefault()?.Value.Trim() ?? "?";
            var title = s.Descendants("ST").FirstOrDefault()?.Value ?? "";
            var body = string.Concat(s.Elements().Skip(1).Where(e => e.Name != "table" && e.Name != "hr" && e.Name != "small").Select(e => e.Value));
            res[no] = (title, body);
        }
        return res;
    }

    private static string Norm(string s) => Regex.Replace(s.ToLowerInvariant(), @"[^a-z0-9]", "");
}
