using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using EjtAdmin.Application.Common.Interfaces;

namespace EjtAdmin.Infrastructure.Security;

public class AllowListHtmlSanitizer : IEjtHtmlSanitizer
{
    private static readonly HashSet<string> Allowed = new(StringComparer.OrdinalIgnoreCase)
    {
        "p","br","hr","b","strong","i","em","u","sub","sup","span","div","blockquote",
        "ul","ol","li","h1","h2","h3","h4","h5","h6","table","thead","tbody","tr","th","td","a"
    };
    private static readonly HashSet<string> Void = new(StringComparer.OrdinalIgnoreCase) { "br", "hr" };

    private static readonly Regex DangerousBlocks = new(@"<(script|style|iframe|object|embed)\b[\s\S]*?</\1\s*>", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex Comments = new(@"<!--[\s\S]*?-->", RegexOptions.Compiled);
    private static readonly Regex Tag = new(@"<(/?)([a-zA-Z][a-zA-Z0-9]*)\b([^>]*)>", RegexOptions.Compiled);
    private static readonly Regex Href = new(@"href\s*=\s*(?:""([^""]*)""|'([^']*)')", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public string Sanitize(string? html)
    {
        if (string.IsNullOrWhiteSpace(html)) return "";
        html = Comments.Replace(DangerousBlocks.Replace(html, ""), "");

        var sb = new StringBuilder();
        var last = 0;
        foreach (Match m in Tag.Matches(html))
        {
            sb.Append(EncodeText(html[last..m.Index]));
            last = m.Index + m.Length;

            var name = m.Groups[2].Value.ToLowerInvariant();
            if (!Allowed.Contains(name)) continue;

            if (m.Groups[1].Value == "/") { if (!Void.Contains(name)) sb.Append($"</{name}>"); continue; }
            if (Void.Contains(name)) { sb.Append($"<{name} />"); continue; }

            if (name == "a" && TrySafeHref(m.Groups[3].Value, out var href))
                sb.Append($"<a href=\"{WebUtility.HtmlEncode(href)}\" rel=\"noopener noreferrer\" target=\"_blank\">");
            else
                sb.Append($"<{name}>");
        }
        sb.Append(EncodeText(html[last..]));
        return sb.ToString();
    }

    private static string EncodeText(string s) => WebUtility.HtmlEncode(WebUtility.HtmlDecode(s));

    private static bool TrySafeHref(string attrs, out string href)
    {
        href = "";
        var m = Href.Match(attrs);
        if (!m.Success) return false;
        var v = (m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value).Trim();
        if (!Uri.TryCreate(v, UriKind.Absolute, out var uri)) return false;
        if (uri.Scheme is not ("http" or "https" or "mailto")) return false;
        href = uri.ToString();
        return true;
    }
}
