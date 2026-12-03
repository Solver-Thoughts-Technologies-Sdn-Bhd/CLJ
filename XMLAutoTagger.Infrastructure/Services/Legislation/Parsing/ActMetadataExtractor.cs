using System.Text.RegularExpressions;
using XMLAutoTagger.Infrastructure.Services.Legislation.Models;
using UglyToad.PdfPig;

namespace XMLAutoTagger.Infrastructure.Services.Legislation.Parsing;

/// <summary>Metadata read from the first pages of the PDF (cover page / title page).</summary>
public sealed record ActMetadata(string? ActNumber, string? ShortName, int? RevisedYear, string? Subject)
{
    /// <summary>"ACT 828" – the form used by NUMBER in the target XML.</summary>
    public string? NumberText => ActNumber == null ? null : "ACT " + ActNumber;
}

public static class ActMetadataExtractor
{
    public const int FirstPages = 3;

    // "Act 828", "Act No. 828", "Act No 828", "Act 828 of 2023"
    private static readonly Regex ActNumberRx = new(
        @"\bAct\s+(?:No\.?\s*)?(?<num>\d{1,4})\b(?:\s+of\s+(?<year>\d{4}))?",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    // Name = text right after the number, up to the first unrelated marker (sentence boundaries, dates, running headers).
    private static readonly Regex NameRx = new(
        @"\bAct\s+(?:No\.?\s*)?\d{1,4}\b(?:\s+of\s+\d{4})?\s*[-–—:.]?\s*(?<name>.+?)" +
        @"(?=\s+(?:REVISED\s+BY\b|Revised\s+up\s+to\b|Date\s+of\s+publication\b|Date\s+appointed\b|THE\s+COMMISSIONER\b|UNDER\s+THE\s+AUTHORITY\b|" +
        @"First\s+enacted\b|An\s+Act\s+to\b|ARRANGEMENT\s+OF\b|LAWS\s+OF\s+MALAYSIA\b|\d{1,2}\s+(?:January|February|March|April|May|June|July|August|September|October|November|December)\b)|$)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex RevisedRx = new(@"\(\s*Revised\s*[-–—]?\s*(?<y>\d{4})\s*\)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    // ---------------------------------------------------------------- entry points
    /// <summary>From lines that were already extracted (pages 1..3 only are used).</summary>
    public static ActMetadata Extract(IEnumerable<PdfLine> allLines, List<string> warn, string? subjectFallback = null)
    {
        var text = Clean(string.Join(" ", allLines.Where(l => l.Page <= FirstPages).Select(l => l.Text)));
        return FromText(text, warn, subjectFallback);
    }

    /// <summary>Standalone: opens the PDF and reads only the first 2-3 pages with PdfPig.</summary>
    public static ActMetadata Extract(Stream pdf, List<string> warn, string? subjectFallback = null)
    {
        using var doc = PdfDocument.Open(pdf);
        var raw = string.Join(" ", doc.GetPages().Take(FirstPages).Select(p => p.Text));
        return FromText(Clean(raw), warn, subjectFallback);
    }

    // ---------------------------------------------------------------- core
    public static ActMetadata FromText(string cleaned, List<string> warn, string? subjectFallback = null)
    {
        var num = ActNumberRx.Match(cleaned);
        if (!num.Success) { warn.Add("Act number not found in the first pages."); return new ActMetadata(null, null, null, subjectFallback); }
        string actNumber = num.Groups["num"].Value;

        // Try each "Act NNN" occurrence until one yields a usable name (cover page first, then running headers).
        string? shortName = null; int? year = null;
        foreach (Match m in NameRx.Matches(cleaned))
        {
            var candidate = m.Groups["name"].Value.Trim().Trim('-', '–', '—', ':', '.', ' ');
            if (candidate.Length < 3 || candidate.Length > 140) continue;
            if (Regex.IsMatch(candidate, @"^\d")) continue;
            (shortName, year) = Normalize(candidate);
            break;
        }
        if (shortName == null) warn.Add("Act short name not found after the Act number.");
        return new ActMetadata(actNumber, shortName, year, subjectFallback);
    }

    /// <summary>
    /// "NATIONAL LAND CODE (Revised—2020)"  -> ("NATIONAL LAND CODE (REVISED 2020)", 2020)
    /// "(Revised 2020) Companies Act"       -> ("Companies Act (Revised 2020)", 2020)
    /// "Companies Act"                      -> ("Companies Act", null)
    /// </summary>
    private static (string Name, int? Year) Normalize(string candidate)
    {
        int? year = null;
        var rv = RevisedRx.Match(candidate);
        string name = candidate;
        if (rv.Success)
        {
            year = int.Parse(rv.Groups["y"].Value);
            name = (candidate[..rv.Index] + " " + candidate[(rv.Index + rv.Length)..]).Trim();   // works for both orders
        }
        name = Regex.Replace(name, @"\s+", " ").Trim();
        if (year == null) return (name, null);

        bool upper = name.Any(char.IsLetter) && !name.Any(char.IsLower);
        return ($"{name} ({(upper ? "REVISED" : "Revised")} {year})", year);
    }

    private static string Clean(string s) => Regex.Replace(s.Replace('\u00A0', ' '), @"\s+", " ").Trim();
}
