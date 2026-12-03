using System.Text.RegularExpressions;
using XMLAutoTagger.Infrastructure.Services.Legislation.Models;

namespace XMLAutoTagger.Infrastructure.Services.Legislation.Parsing;

/// <summary>
/// Parses the unnumbered "NOTES" pages (2-column tables: reference | modification) and attaches each entry
/// to the section/schedule it refers to (the reference XML places NOTES at the end of the section).
/// </summary>
public static class NotesParser
{
    private static readonly Regex Header = new(
        @"^(NOTES|Provisions of the( Modification)?|National Land Code|Modification|Provisions of the National Land Code( Modification)?)$", RegexOptions.Compiled);
    private static readonly Regex RefStart = new(
        @"^(The whole|Sections?\b|Subsections?\b|Paragraphs?\b|Subparagraphs?\b|Subsubparagraphs?\b|Proviso\b|Heading\b|New Sections?\b|(First|Second|Third|Fourth|Fifth|Sixth|Seventh|Eighth|Ninth|Tenth|Eleventh|Twelfth|Thirteenth|Fourteenth|Fifteenth|Sixteenth) Schedule)",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    public static List<NoteEntry> Parse(List<PdfLine> lines, ConversionOptions o, List<string> warn)
    {
        var entries = new List<NoteEntry>();
        var content = lines.Where(l => !Header.IsMatch(l.Text.Trim())).ToList();
        if (content.Count == 0) return entries;

        double W = content[0].PageWidth;
        double split;
        if (o.NotesColumnSplitX.HasValue) split = o.NotesColumnSplitX.Value;
        else
        {
            var rights = content.Where(l => l.Left > 0.30 * W).Select(l => l.Left).OrderBy(x => x).ToList();
            split = (rights.Count > 0 ? rights[(int)(rights.Count * 0.10)] : 0.38 * W) - 8;
        }
        double baseIndent = split + 8;

        NoteEntry? cur = null;
        foreach (var l in content)
        {
            var left = l.Words.Where(w => w.Left < split).ToList();
            var right = l.Words.Where(w => w.Left >= split).ToList();
            var leftText = string.Join(" ", left.Select(w => w.Text));

            if (leftText.Length > 0)
            {
                if (RefStart.IsMatch(leftText)) { cur = new NoteEntry { Ref = leftText }; entries.Add(cur); }
                else if (cur != null && cur.Rows.Count == 0) cur.Ref += " " + leftText;
            }
            if (right.Count == 0 || cur == null) continue;

            var rText = string.Join(" ", right.Select(w => w.Text));
            var rHtml = new PdfLine { Words = right, Left = right[0].Left }.Html;
            double indent = right[0].Left > baseIndent + 14 ? 0.75 : 0.5;
            var lastRow = cur.Rows.LastOrDefault();

            if (rText.StartsWith("—see") || rText.StartsWith("-see"))
            {
                var row = new NoteRow { Kind = NoteRowKind.Citation };
                row.Html.Add(Normalizer.Cite(Regex.Replace(rText, @"^[—-]", "")));
                cur.Rows.Add(row);
            }
            else if (lastRow is { Kind: NoteRowKind.Citation } && lastRow.Html[^1].EndsWith(";"))
                lastRow.Html.Add(Normalizer.Cite(rText));
            else if (lastRow is { Kind: NoteRowKind.Text } && !NewRow(lastRow, rText, l))
                lastRow.Html[0] = Normalizer.JoinHtml(new[] { lastRow.Html[0], rHtml });
            else
            {
                var row = new NoteRow { Kind = NoteRowKind.Text, Indent = indent };
                row.Html.Add(rHtml);
                cur.Rows.Add(row);
            }
        }
        return entries;
    }

    private static bool NewRow(NoteRow last, string text, PdfLine l)
    {
        if (Regex.IsMatch(text, @"^\(\d+[A-Za-z]?\)|^\([a-z]{1,3}\)|^[‘'""]")) return true;
        var plain = Regex.Replace(last.Html[0], "<[^>]+>", "");
        if (Regex.IsMatch(plain, @"[.;:—]$") && (l.GapBefore > 0.5 || char.IsUpper(text[0]))) return true;
        return false;
    }

    // -------------------------------------------------------------- attach
    public static string? SectionKey(string reference)
    {
        if (Regex.IsMatch(reference, @"^The whole", RegexOptions.IgnoreCase)) return null;
        if (Regex.IsMatch(reference, @"^\w+ Schedule", RegexOptions.IgnoreCase)) return null;
        var m = Regex.Match(reference, @"(?<![\(\d])(\d+)([A-Za-z]{0,2})(?![\w])");
        return m.Success ? m.Groups[1].Value + m.Groups[2].Value.ToUpperInvariant() : null;
    }

    public static string? ScheduleOrdinal(string reference, out bool isForm)
    {
        isForm = false;
        var m = Regex.Match(reference, @"^(\w+) Schedule", RegexOptions.IgnoreCase);
        if (!m.Success) return null;
        isForm = Regex.IsMatch(reference, @"\bForms?\b", RegexOptions.IgnoreCase);
        return m.Groups[1].Value.ToLowerInvariant();
    }

    public static void AttachToSections(List<NoteEntry> entries, List<SectionNode> sections, List<string> warn)
    {
        var map = new Dictionary<string, SectionNode>();
        foreach (var s in sections)
        {
            map[s.Number] = s;
            var r = Regex.Match(s.Number, @"^(\d+)-(\d+)$");
            if (r.Success) for (int i = int.Parse(r.Groups[1].Value); i <= int.Parse(r.Groups[2].Value); i++) map[i.ToString()] = s;
        }
        foreach (var e in entries)
        {
            var key = SectionKey(e.Ref);
            if (key == null) continue;
            if (map.TryGetValue(key, out var sec)) sec.Notes.Add(e);
            else warn.Add($"Note '{e.Ref}' could not be matched to a section.");
        }
    }
}
