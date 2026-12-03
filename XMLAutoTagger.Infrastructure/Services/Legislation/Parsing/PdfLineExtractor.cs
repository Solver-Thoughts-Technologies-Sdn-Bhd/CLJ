using XMLAutoTagger.Infrastructure.Services.Legislation.Models;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace XMLAutoTagger.Infrastructure.Services.Legislation.Parsing;

/// <summary>Turns a PDF into positioned text lines (italic/bold from font names) and repairs words split by letter-spacing.</summary>
public static class PdfLineExtractor
{
    public static (List<PdfLine> Lines, int Pages) Extract(Stream pdf, IWordLexicon? lexicon = null, ConversionOptions? options = null, Action<int, int>? onPage = null)
    {
        var o = options ?? new ConversionOptions();
        var result = new List<PdfLine>();
        int pages = 0;
        using var doc = PdfDocument.Open(pdf);
        foreach (Page page in doc.GetPages())
        {
            pages++;
            onPage?.Invoke(pages, doc.NumberOfPages);
            var words = page.GetWords()
                .Where(w => !string.IsNullOrWhiteSpace(w.Text))
                .OrderByDescending(w => w.BoundingBox.Bottom)
                .ThenBy(w => w.BoundingBox.Left)
                .ToList();

            var groups = new List<List<Word>>();
            foreach (var w in words)
            {
                var g = groups.LastOrDefault();
                if (g != null)
                {
                    var f = g[0].BoundingBox;
                    if (Math.Abs(f.Bottom - w.BoundingBox.Bottom) <= Math.Max(2.0, 0.45 * f.Height)) { g.Add(w); continue; }
                }
                groups.Add(new List<Word> { w });
            }

            PdfLine? prev = null;
            foreach (var g in groups)
            {
                var ordered = g.OrderBy(w => w.BoundingBox.Left).ToList();
                var pw = ordered.Select(w => new PdfWord(
                    Normalizer.Clean(w.Text), w.BoundingBox.Left, w.BoundingBox.Right,
                    IsItalic(w.FontName), IsBold(w.FontName))).Where(w => w.Text.Length > 0).ToList();
                if (pw.Count == 0) continue;

                double top = ordered.Max(w => w.BoundingBox.Top), bottom = ordered.Min(w => w.BoundingBox.Bottom);
                if (o.EnableWordRepair && lexicon != null)
                    pw = WordRepair.Repair(pw, Math.Max(1.0, top - bottom), lexicon, o);

                var line = new PdfLine
                {
                    Page = page.Number, PageWidth = page.Width, PageHeight = page.Height,
                    Left = ordered.Min(w => w.BoundingBox.Left), Right = ordered.Max(w => w.BoundingBox.Right),
                    Top = top, Bottom = bottom, Words = pw
                };
                line.GapBefore = prev == null ? 0 : Math.Max(0, (prev.Bottom - line.Top) / Math.Max(1.0, line.Top - line.Bottom));
                result.Add(line);
                prev = line;
            }
        }
        return (result, pages);
    }

    private static bool IsItalic(string? f) => f != null &&
        (f.Contains("Italic", StringComparison.OrdinalIgnoreCase) || f.Contains("Oblique", StringComparison.OrdinalIgnoreCase) || f.EndsWith("-It") || f.Contains(",It"));
    private static bool IsBold(string? f) => f != null && f.Contains("Bold", StringComparison.OrdinalIgnoreCase);
}
