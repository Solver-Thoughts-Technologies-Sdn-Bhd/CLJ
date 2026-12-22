using LegalXml.Contracts;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Graphics;

namespace LegalXml.Infrastructure.Text;
using LegalXml.Contracts;

/// <summary>
/// Reads a PDF into the layout model the parsers consume: baseline-grouped
/// words with font attributes plus vector ruling lines for table detection.
/// </summary>
public sealed class PdfPigLayoutReader : IPdfLayoutReader
{
    /// <summary>Maximum vertical deviation (pt) for two words to share a baseline.</summary>
    private const double BaselineTolerance = 2.0;

    /// <summary>Words further apart than this on the same baseline break the line.</summary>
    private readonly double _horizontalBreakGap;

    public PdfPigLayoutReader(double horizontalBreakGap = 60.0)
    {
        _horizontalBreakGap = horizontalBreakGap;
    }

    public IReadOnlyList<PdfPageModel> Read(string pdfPath)
    {
        try
        {
            using var doc = PdfDocument.Open(pdfPath);
            var pages = new List<PdfPageModel>(doc.NumberOfPages);
            for (var i = 1; i <= doc.NumberOfPages; i++)
            {
                pages.Add(BuildPage(doc.GetPage(i), i));
            }
            return pages;
        }
        catch (DocumentExtractionException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new PdfAccessException($"Unable to read PDF '{pdfPath}': {ex.Message}", ex);
        }
    }

    private static bool IsBoldFont(string name) =>
        name.Contains("Bold", StringComparison.OrdinalIgnoreCase) || name.Contains("-SC", StringComparison.OrdinalIgnoreCase);

    private static bool IsItalicFont(string name) =>
        name.Contains("Italic", StringComparison.OrdinalIgnoreCase);

    private PdfPageModel BuildPage(UglyToad.PdfPig.Content.Page page, int number)
    {
        var words = page.GetWords()
            .Select(w =>
            {
                var letter = w.Letters.FirstOrDefault();
                var details = letter?.FontDetails;
                var styles = new List<PdfLetterStyle>();
                foreach (var l in w.Letters)
                {
                    var b = l.FontDetails.IsBold || IsBoldFont(l.FontDetails.Name);
                    var i2 = l.FontDetails.IsItalic || IsItalicFont(l.FontDetails.Name);
                    foreach (var ch in l.Value)
                        styles.Add(new PdfLetterStyle(ch, b, i2));
                }
                if (styles.Count != w.Text.Length)
                {
                    var fallbackBold = (details?.IsBold ?? false) || IsBoldFont(details?.Name ?? "");
                    var fallbackItalic = (details?.IsItalic ?? false) || IsItalicFont(details?.Name ?? "");
                    styles = w.Text.Select(c => new PdfLetterStyle(c, fallbackBold, fallbackItalic)).ToList();
                }
                return new PdfWord(
                    w.Text,
                    w.BoundingBox.Left,
                    w.BoundingBox.Bottom,
                    w.BoundingBox.Right,
                    w.BoundingBox.Bottom,
                    letter?.FontSize ?? 0,
                    details?.Name ?? "",
                    details?.IsBold ?? false,
                    details?.IsItalic ?? false,
                    styles);
            })
            .OrderByDescending(w => w.Y)
            .ThenBy(w => w.X)
            .ToList();

        var lines = new List<PdfLine>();
        foreach (var group in GroupByBaseline(words))
        {
            // Split a baseline group into separate visual lines when a large gap appears.
            var run = new List<PdfWord>();
            PdfWord? prev = null;
            foreach (var w in group)
            {
                if (prev != null && w.X - prev.Right > _horizontalBreakGap)
                {
                    if (run.Count > 0) lines.Add(MakeLine(run));
                    run.Clear();
                }
                run.Add(w);
                prev = w;
            }
            if (run.Count > 0) lines.Add(MakeLine(run));
        }

        var vectors = page.Paths
            .SelectMany(ExtractSegments)
            .ToList();

        return new PdfPageModel
        {
            Number = number,
            Width = page.Width,
            Height = page.Height,
            Lines = lines.OrderByDescending(l => l.Baseline).ToList(),
            VectorLines = vectors,
        };
    }

    private static PdfLine MakeLine(List<PdfWord> run) => new()
    {
        Baseline = run.Average(w => w.Y),
        Words = run.OrderBy(w => w.X).ToList(),
    };

    private static IEnumerable<List<PdfWord>> GroupByBaseline(List<PdfWord> words)
    {
        var current = new List<PdfWord>();
        double? currentBaseline = null;
        foreach (var w in words)
        {
            if (currentBaseline is null || Math.Abs(w.Y - currentBaseline.Value) <= BaselineTolerance)
            {
                current.Add(w);
                currentBaseline ??= w.Y;
            }
            else
            {
                if (current.Count > 0) yield return current;
                current = [w];
                currentBaseline = w.Y;
            }
        }
        if (current.Count > 0) yield return current;
    }

    private static IEnumerable<PdfVectorLine> ExtractSegments(UglyToad.PdfPig.Graphics.PdfPath path)
    {
        if (!path.IsStroked && !path.IsFilled) yield break;

        for (var s = 0; s < path.Count; s++)
        {
            var subpath = path[s];
            double curX = 0, curY = 0, startX = 0, startY = 0;
            var hasCurrent = false;
            foreach (var cmd in subpath.Commands)
            {
                switch (cmd)
                {
                    case UglyToad.PdfPig.Graphics.Operations.PathConstruction.BeginNewSubpath begin:
                        curX = begin.X; curY = begin.Y; startX = curX; startY = curY; hasCurrent = true;
                        break;
                    case UglyToad.PdfPig.Graphics.Operations.PathConstruction.AppendStraightLineSegment line:
                        if (hasCurrent)
                        {
                            if (Math.Abs(curY - line.Y) < 0.6 || Math.Abs(curX - line.X) < 0.6)
                            {
                                yield return new PdfVectorLine(curX, curY, line.X, line.Y, path.LineWidth);
                            }
                            curX = line.X; curY = line.Y;
                        }
                        break;
                    case UglyToad.PdfPig.Graphics.Operations.PathConstruction.CloseSubpath:
                        if (hasCurrent && (Math.Abs(curY - startY) > 0.6 && Math.Abs(curX - startX) > 0.6))
                        {
                            yield return new PdfVectorLine(curX, curY, startX, startY, path.LineWidth);
                        }
                        curX = startX; curY = startY;
                        break;
                }
            }
        }
    }
}
