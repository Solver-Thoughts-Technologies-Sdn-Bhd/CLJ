using System.Text.RegularExpressions;
using XMLAutoTagger.Infrastructure.Services.Legislation.Models;

namespace XMLAutoTagger.Infrastructure.Services.Legislation.Parsing;

public sealed class DocumentRegions
{
    public List<PdfLine> Front { get; set; } = new();
    public List<PdfLine> Toc { get; set; } = new();
    public List<PdfLine> Preamble { get; set; } = new();
    public List<PdfLine> Body { get; set; } = new();
    public List<PdfLine> Schedules { get; set; } = new();
    public List<PdfLine> Amendments { get; set; } = new();
    public List<PdfLine> NoteLines { get; set; } = new();
}

public static class DocumentSplitter
{
    // ------------------------------------------------------------------ schedule headings
    // Everything is matched on the "key" of a line (lower-case letters/digits only), so spacing glitches such as
    // "S ixteenth Schedu le", punctuation ("Seventh Schedule—A") and case ("SECOND SCHEDULE") do not matter.
    private const string OrdWords = "first|second|third|fourth|fifth|sixth|seventh|eighth|eight|ninth|tenth|eleventh|twelfth|thirteenth|fourteenth|fifteenth|sixteenth";
    private static readonly string[] Ords = { "first", "second", "third", "fourth", "fifth", "sixth", "seventh", "eighth", "ninth", "tenth", "eleventh", "twelfth", "thirteenth", "fourteenth", "fifteenth", "sixteenth" };

    private static readonly Regex KeyOrdinalFirst = new($@"^({OrdWords})schedule(a|b)?(repealed)?$", RegexOptions.Compiled);          // "Second Schedule"
    private static readonly Regex KeyNumberAfter  = new(@"^schedule(\d{1,2}|[ivxl]{1,5})(a|b)?(repealed)?$", RegexOptions.Compiled);   // "SCHEDULE 9", "Schedule IX"
    private static readonly Regex KeyNumberBefore = new(@"^(\d{1,2})(?:st|nd|rd|th)?schedule(a|b)?(repealed)?$", RegexOptions.Compiled); // "9th Schedule"
    private static readonly Regex KeySingle       = new(@"^schedule(repealed)?$", RegexOptions.Compiled);                              // "SCHEDULE" (only one)

    /// <summary>
    /// True for any schedule heading style. <paramref name="word"/> is the ordinal word ("first".."sixteenth");
    /// numeric forms ("SCHEDULE 9", "9th Schedule", "Schedule IX") are mapped to the matching ordinal (1..16).
    /// </summary>
    public static bool TryScheduleHead(string text, out string word, out string suffix)
    {
        word = ""; suffix = "";
        var key = Normalizer.Key(text);

        var m = KeyOrdinalFirst.Match(key);
        if (m.Success)
        {
            word = m.Groups[1].Value == "eight" ? "eighth" : m.Groups[1].Value;
            suffix = m.Groups[2].Success ? m.Groups[2].Value.ToUpperInvariant() : "";
            return true;
        }
        foreach (var rx in new[] { KeyNumberAfter, KeyNumberBefore })
        {
            m = rx.Match(key);
            if (!m.Success) continue;
            int n = ToNumber(m.Groups[1].Value);
            if (n < 1 || n > Ords.Length) return false;
            word = Ords[n - 1];
            suffix = m.Groups[2].Success ? m.Groups[2].Value.ToUpperInvariant() : "";
            return true;
        }
        if (KeySingle.IsMatch(key)) { word = "first"; return true; }
        return false;
    }

    /// <summary>Is this the heading of the first (or only) schedule: "First Schedule", "Schedule 1", "Schedule I", "1st Schedule", "Schedule".</summary>
    private static bool IsFirstScheduleHead(string text) =>
        TryScheduleHead(text, out var w, out var suffix) && w == "first" && suffix.Length == 0 &&
        !Normalizer.Key(text).EndsWith("repealed");

    private static int ToNumber(string s)
    {
        if (int.TryParse(s, out var n)) return n;
        var map = new Dictionary<char, int> { ['i'] = 1, ['v'] = 5, ['x'] = 10, ['l'] = 50 };
        int tot = 0;
        for (int i = 0; i < s.Length; i++)
        {
            int c = map[s[i]], nx = i + 1 < s.Length ? map[s[i + 1]] : 0;
            tot += c < nx ? -c : c;
        }
        return tot;
    }

    // ------------------------------------------------------------------ body start
    // "Division I—INTRODUCTORY", "DIVISION 1", "Part One—PRELIMINARY", "PART I", "Part 1", "Chapter 1".
    // \b after the numeral rejects "II", "Two", "10" etc.
    private static readonly Regex BodyStartRx = new(
        @"^\s*(?:DIVISION|PART|CHAPTER)\s+(?:I|1|ONE|FIRST)\b(?!\s*\()", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex FirstSectionRx = new(@"^\s*\*?1\.(?:\s|$)", RegexOptions.Compiled);

    private static bool IsBodyStart(PdfLine l) => BodyStartRx.IsMatch(l.Text);

    private static string K(PdfLine l) => Normalizer.Key(l.Text);

    // ------------------------------------------------------------------ split
    public static DocumentRegions Split(List<PdfLine> all, ConversionOptions o, List<string> warn)
    {
        var notesPages = all.GroupBy(l => l.Page)
            .Where(g => g.Any(l => K(l) == "notes") && g.Any(l => K(l).StartsWith("provisionsofthe")))
            .Select(g => g.Key).ToHashSet();

        var r = new DocumentRegions { NoteLines = NoiseFilter.Strip(all.Where(l => notesPages.Contains(l.Page)), o) };
        var rest = NoiseFilter.Strip(all.Where(l => !notesPages.Contains(l.Page)), o);

        // A failed search returns -1, and a search that starts from -1 must not run (this was the "index out of range" bug).
        int Find(Func<PdfLine, bool> p, int from = 0, int to = -1)
        {
            if (from < 0) return -1;
            int end = to < 0 ? rest.Count : Math.Min(to, rest.Count);
            for (int i = from; i < end; i++) if (p(rest[i])) return i;
            return -1;
        }

        // ---- table of contents start
        int iToc = Find(l => K(l).StartsWith("arrangementofsection"));
        if (iToc < 0) { warn.Add("Marker not found: 'ARRANGEMENT OF SECTIONS'."); return r; }

        // ---- iTocEnd: the LAST schedule heading of the TOC, in any style ("Sixteenth Schedule", "SECOND SCHEDULE", "SCHEDULE 9").
        // TOC schedule entries are consecutive lines; they end before the preamble ("An Act ...") or the body, whichever comes first.
        int iPreAny = Find(l => K(l).StartsWith("anact"), iToc + 1);
        int tocLimit = iPreAny > 0 ? iPreAny : rest.Count;
        int firstHead = Find(l => TryScheduleHead(l.Text, out _, out _), iToc + 1, tocLimit);
        int iTocEnd = -1;
        if (firstHead >= 0)
        {
            iTocEnd = firstHead;
            int misses = 0;
            for (int i = firstHead + 1; i < tocLimit && misses <= 2; i++)
            {
                if (TryScheduleHead(rest[i].Text, out _, out _)) { iTocEnd = i; misses = 0; }
                else misses++;
            }
        }
        else if (iPreAny > 0) iTocEnd = iPreAny - 1;          // Act without schedules: TOC ends right before the preamble
        if (iTocEnd < 0) { warn.Add("Marker not found: end of the Arrangement of Sections (last schedule heading)."); return r; }

        // ---- preamble ("An Act to ..."): optional
        int iPre = Find(l => K(l).StartsWith("anact"), iTocEnd + 1);
        int bodySearchFrom = iPre >= 0 ? iPre : iTocEnd + 1;
        if (iPre < 0) warn.Add("Info: preamble ('An Act to ...') not found; continuing without it.");

        // ---- iBody: Division I / Part One / PART I / Part 1 / Chapter 1, else the first section "1."
        int iBody = Find(IsBodyStart, bodySearchFrom);
        if (iBody < 0) iBody = Find(l => FirstSectionRx.IsMatch(l.Text), bodySearchFrom);
        if (iBody < 0) { warn.Add("Marker not found: body start (Division/Part/Chapter I-One-1, or section 1)."); return r; }
        if (iPre >= iBody) iPre = -1;

        // ---- iSched: "First Schedule", "Schedule 1", "Schedule I", "1st Schedule" or a lone "SCHEDULE"
        int iSched = Find(l => IsFirstScheduleHead(l.Text), iBody + 1);
        if (iSched < 0) iSched = Find(l => TryScheduleHead(l.Text, out _, out _), iBody + 1);   // fall back to any schedule heading
        if (iSched < 0) warn.Add("Info: no schedules found.");

        // ---- iParticulars: the "LIST OF AMENDMENTS" heading ends the schedules
        int iParticulars = Find(l => K(l) == "listofamendments", iSched >= 0 ? iSched : iBody);
        if (iParticulars < 0) warn.Add("Marker not found: 'LIST OF AMENDMENTS'.");

        // Schedules end at the title block ("LAWS OF MALAYSIA / Act n / NAME / (Revised) / Particulars ...") that precedes that list.
        int contentEnd = rest.Count;
        if (iParticulars >= 0)
        {
            contentEnd = iParticulars;
            int floor = Math.Max(iSched >= 0 ? iSched : iBody, iParticulars - 15);
            for (int i = iParticulars - 1; i >= floor; i--)
                if (K(rest[i]) == "lawsofmalaysia") { contentEnd = i; break; }
            while (contentEnd > (iSched >= 0 ? iSched : iBody) && K(rest[contentEnd - 1]).StartsWith("particularsunder")) contentEnd--;
        }

        int iAmendEnd = iParticulars < 0 ? -1
            : Find(l => K(l).StartsWith("listoflawsorparts") || K(l).StartsWith("listofsectionsamended"), iParticulars + 1);
        if (iAmendEnd < 0) iAmendEnd = rest.Count;

        // ---- slice
        int bodyEnd = iSched >= 0 ? iSched : contentEnd;
        r.Front = rest.Take(iToc).ToList();
        r.Toc = rest.Skip(iToc + 1).Take(iTocEnd - iToc).ToList();
        if (iPre >= 0) r.Preamble = rest.Skip(iPre).Take(iBody - iPre).ToList();
        r.Body = rest.Skip(iBody).Take(bodyEnd - iBody).ToList();
        if (iSched >= 0) r.Schedules = rest.Skip(iSched).Take(contentEnd - iSched).ToList();
        if (iParticulars >= 0) r.Amendments = rest.Skip(iParticulars).Take(iAmendEnd - iParticulars).ToList();
        return r;
    }
}
