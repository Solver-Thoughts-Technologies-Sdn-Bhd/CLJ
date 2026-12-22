using System.Text.RegularExpressions;
using LegalXml.Contracts;

namespace LegalXml.Parsers.StateSubsidiary;

/// <summary>
/// Finds schedule headings and reconstructs table-like rows from positioned PDF
/// words. Heading vocabulary, ordinal words, and layout thresholds are supplied by
/// the State subsidiary JSON rules; this extractor contains no sample names,
/// schedule numbers, page offsets, or language-specific title literals.
/// </summary>
public sealed class ScheduleTableExtractor
{
    private readonly SubsidiaryScheduleDetectionRules _rules;

    public ScheduleTableExtractor(SubsidiaryScheduleDetectionRules rules) =>
        _rules = rules ?? throw new ArgumentNullException(nameof(rules));

    public bool IsScheduleHeading(
        PdfPageModel page,
        PdfLine line,
        DetectedLanguage language,
        out int scheduleNumber,
        out string title)
    {
        scheduleNumber = 0;
        title = "";
        var languageName = language.ToXmlValue();
        foreach (var rule in _rules.HeadingPatterns.Where(rule =>
                     string.IsNullOrWhiteSpace(rule.Language)
                     || string.Equals(rule.Language, languageName, StringComparison.OrdinalIgnoreCase)))
        {
            var match = Regex.Match(line.Text.Trim(), rule.Pattern,
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (!match.Success) continue;

            var ordinalText = match.Groups["ordinal"].Success
                ? match.Groups["ordinal"].Value
                : match.Groups.Count > 1 ? match.Groups[1].Value : "";
            if (!TryParseOrdinal(ordinalText, language, out scheduleNumber)) continue;

            var isBold = line.Words.Count > 0 && line.Words.All(word =>
                word.IsBold || word.FontName.Contains("Bold", StringComparison.OrdinalIgnoreCase));
            var isCentered = Math.Abs(((line.X0 + line.X1) / 2d) - (page.Width / 2d)) <= _rules.CenterTolerance;
            var isUppercaseHeading = line.Text.Equals(line.Text.ToUpperInvariant(), StringComparison.Ordinal);
            var isInHeadingZone = line.Baseline >= page.Height * 0.70;

            // Small-caps fonts also appear in arrangement/contents pages, so
            // they are not treated as bold by themselves. Centered headings can
            // appear partway down a page when consecutive schedules share it;
            // uppercase text is only a heading cue in the top zone. Ordinary
            // left-aligned contents entries therefore do not become schedules.
            if (!isBold && !isCentered && !(isUppercaseHeading && isInHeadingZone))
            {
                scheduleNumber = 0;
                continue;
            }

            title = Regex.Replace(line.Text.Trim(), @"\s+", " ");
            return true;
        }
        return false;
    }

    public int? FindFirstSchedulePage(IReadOnlyList<PdfPageModel> pages, DetectedLanguage language)
    {
        foreach (var page in pages)
        foreach (var line in page.Lines.OrderByDescending(line => line.Baseline))
            if (IsScheduleHeading(page, line, language, out _, out _))
                return page.Number;
        return null;
    }

    public IReadOnlyList<DetectedSchedule> Extract(
        IReadOnlyList<PdfPageModel> pages,
        DetectedLanguage language)
    {
        var occurrences = new List<(int PageIndex, int LineIndex, PdfPageModel Page, PdfLine Line, int Number, string Title)>();
        for (var pageIndex = 0; pageIndex < pages.Count; pageIndex++)
        {
            var page = pages[pageIndex];
            var lines = page.Lines.OrderByDescending(line => line.Baseline).ToList();
            for (var lineIndex = 0; lineIndex < lines.Count; lineIndex++)
            {
                var line = lines[lineIndex];
                if (IsScheduleHeading(page, line, language, out var number, out var title))
                    occurrences.Add((pageIndex, lineIndex, page, line, number, title));
            }
        }

        var schedules = new List<DetectedSchedule>();
        for (var i = 0; i < occurrences.Count; i++)
        {
            var current = occurrences[i];
            var next = i + 1 < occurrences.Count ? occurrences[i + 1] : default;
            var content = new List<PdfLine>();
            for (var pageIndex = current.PageIndex; pageIndex < pages.Count; pageIndex++)
            {
                var page = pages[pageIndex];
                var ordered = page.Lines.OrderByDescending(line => line.Baseline).ToList();
                var lineStart = pageIndex == current.PageIndex ? current.LineIndex + 1 : 0;
                var lineEnd = i + 1 < occurrences.Count && pageIndex == next.PageIndex
                    ? next.LineIndex
                    : ordered.Count;
                for (var lineIndex = lineStart; lineIndex < lineEnd; lineIndex++)
                    content.Add(ordered[lineIndex]);
                if (i + 1 < occurrences.Count && pageIndex == next.PageIndex) break;
            }

            var tables = ExtractTables(content, language);
            var endPage = i + 1 < occurrences.Count
                ? next.PageIndex == current.PageIndex ? current.Page.Number : next.Page.Number - 1
                : pages.LastOrDefault()?.Number ?? current.Page.Number;
            schedules.Add(new DetectedSchedule(
                current.Number,
                current.Title,
                current.Page.Number,
                endPage,
                content,
                tables));
        }
        return schedules;
    }

    private IReadOnlyList<DetectedScheduleTable> ExtractTables(
        IReadOnlyList<PdfLine> lines,
        DetectedLanguage language)
    {
        var groups = new List<List<(PdfLine Line, IReadOnlyList<string> Cells)>>();
        List<(PdfLine Line, IReadOnlyList<string> Cells)>? active = null;
        foreach (var line in lines)
        {
            var cells = SplitColumns(line);
            if (cells.Count >= 2)
            {
                active ??= [];
                active.Add((line, cells));
                continue;
            }
            if (active is { Count: >= 1 }) groups.Add(active);
            active = null;
        }
        if (active is { Count: >= 1 }) groups.Add(active);

        var minimumRows = Math.Max(1, _rules.MinimumRows);
        return groups
            .Where(rows => rows.Count >= minimumRows
                           || (rows.Count > 0 && rows.Any(row => HasTableKeyword(
                               string.Join(" ", row.Cells), language))))
            .Select(rows => new DetectedScheduleTable(
                rows.Select(row => row.Cells).ToList(),
                rows.Select(row => row.Line).ToList()))
            .ToList();
    }

    private bool HasTableKeyword(string text, DetectedLanguage language)
    {
        var languageName = language.ToXmlValue();
        return _rules.TableKeywords.Any(rule =>
            (string.IsNullOrWhiteSpace(rule.Language)
             || string.Equals(rule.Language, languageName, StringComparison.OrdinalIgnoreCase))
            && Regex.IsMatch(text, rule.Pattern,
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant));
    }

    private IReadOnlyList<string> SplitColumns(PdfLine line)
    {
        if (line.Words.Count == 0) return [];
        var cells = new List<string>();
        var buffer = new List<string> { line.Words[0].Text };
        var right = line.Words[0].Right;
        for (var index = 1; index < line.Words.Count; index++)
        {
            var word = line.Words[index];
            if (word.X - right > _rules.TableColumnGap)
            {
                cells.Add(string.Join(" ", buffer));
                buffer.Clear();
            }
            buffer.Add(word.Text);
            right = word.Right;
        }
        if (buffer.Count > 0) cells.Add(string.Join(" ", buffer));
        return cells;
    }

    private bool TryParseOrdinal(string raw, DetectedLanguage language, out int value)
    {
        value = 0;
        var ordinal = Regex.Replace(raw.Trim().Trim('.', ',', ':', ';'), @"\s+", " ").ToLowerInvariant();
        var map = language == DetectedLanguage.Malaysian
            ? _rules.MalaysianOrdinalMap
            : _rules.EnglishOrdinalMap;
        if (map.TryGetValue(ordinal, out value)) return true;

        foreach (var pattern in _rules.NumericOrdinalPatterns)
        {
            var match = Regex.Match(ordinal, pattern,
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (match.Success)
            {
                var numberText = match.Groups["value"].Success
                    ? match.Groups["value"].Value
                    : match.Groups.Count > 1 ? match.Groups[1].Value : match.Value;
                if (int.TryParse(numberText, out value)) return value > 0;
            }
        }

        if (Regex.IsMatch(ordinal, @"^[ivxlcdm]+$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
        {
            value = RomanToInt(ordinal);
            return value > 0;
        }
        return false;
    }

    private static int RomanToInt(string value)
    {
        var values = new Dictionary<char, int>
        {
            ['i'] = 1, ['v'] = 5, ['x'] = 10, ['l'] = 50,
            ['c'] = 100, ['d'] = 500, ['m'] = 1000,
        };
        var total = 0;
        var previous = 0;
        foreach (var character in value.ToLowerInvariant().Reverse())
        {
            var current = values[character];
            total += current < previous ? -current : current;
            previous = Math.Max(previous, current);
        }
        return total;
    }
}

public sealed record DetectedSchedule(
    int Number,
    string Title,
    int StartPage,
    int EndPage,
    IReadOnlyList<PdfLine> ContentLines,
    IReadOnlyList<DetectedScheduleTable> Tables);

public sealed record DetectedScheduleTable(
    IReadOnlyList<IReadOnlyList<string>> Rows,
    IReadOnlyList<PdfLine> SourceLines);
