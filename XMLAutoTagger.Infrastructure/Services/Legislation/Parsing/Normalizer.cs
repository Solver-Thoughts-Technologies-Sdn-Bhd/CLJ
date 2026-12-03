using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace XMLAutoTagger.Infrastructure.Services.Legislation.Parsing;

public static class Normalizer
{
    public static string Clean(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        return s.Replace('\u00A0', ' ').Replace('“', '"').Replace('”', '"')
                .Replace('‘', '\'').Replace('’', '\'').Replace("ﬁ", "fi").Replace("ﬂ", "fl").Trim();
    }

    /// <summary>Escapes for inline-XML parsing. Em dash becomes the literal text "&amp;mdash;" as in the reference XML.</summary>
    public static string EscapeHtml(string s) =>
        s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("—", "&amp;mdash;");

    /// <summary>Plain-text version for XText nodes (em dash -> "&mdash;" literal).</summary>
    public static string Dash(string s) => s.Replace("—", "&mdash;");

    public static string Key(string s) => Regex.Replace(s.ToLowerInvariant(), "[^a-z0-9]", "");

    public static string JoinHtml(IEnumerable<string> parts) =>
        Regex.Replace(string.Join(" ", parts.Where(p => p.Length > 0)), @"</i>\s+<i>", " ");

    /// <summary>"P.U. (A) 56/1974" -> "PU(A) 56/1974"; "P.U. 91/1967" -> "PU 91/1967".</summary>
    public static string Cite(string s)
    {
        s = Regex.Replace(s, @"P\.U\.\s*\(A\)\s*", "PU(A) ");
        return Regex.Replace(s, @"P\.U\.\s*", "PU ");
    }
}

public static class Inline
{
    /// <summary>Parse escaped inline markup (&lt;i&gt;, &lt;b&gt;, &lt;br/&gt;) into XLinq nodes.</summary>
    public static List<XNode> Nodes(string html)
    {
        if (string.IsNullOrEmpty(html)) return new();
        var root = XElement.Parse("<r>" + html + "</r>", LoadOptions.PreserveWhitespace);
        return root.Nodes().ToList();
    }
}
