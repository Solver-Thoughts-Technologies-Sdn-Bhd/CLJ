using EjtAdmin.Application.Common.Interfaces;
using EjtAdmin.Application.Features.EjtIssues;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.DocumentLayoutAnalysis.WordExtractor;

namespace EjtAdmin.Infrastructure.Extraction;

public class PdfPigLineReader : IEjtPdfLineReader
{
    private const double MinBodyPointSize = 8.8;
    private const double SameLineTolerance = 3.0;

    public IReadOnlyList<PdfLine> Read(byte[] pdfBytes)
    {
        var result = new List<PdfLine>();
        using var doc = PdfDocument.Open(pdfBytes);

        foreach (var page in doc.GetPages())
        {
            var letters = page.Letters.Where(l => l.PointSize >= MinBodyPointSize).ToList();
            var words = NearestNeighbourWordExtractor.Instance.GetWords(letters)
                .Where(w => w.Letters.Count > 0)
                .OrderByDescending(w => w.Letters[0].StartBaseLine.Y)
                .ToList();

            var current = new List<Word>();
            double lineY = double.NaN;
            void Flush()
            {
                if (current.Count == 0) return;
                var ordered = current.OrderBy(w => w.BoundingBox.Left).ToList();
                var ls = ordered.SelectMany(w => w.Letters).Where(l => !string.IsNullOrWhiteSpace(l.Value)).ToList();
                if (ls.Count > 0)
                {
                    result.Add(new PdfLine(
                        page.Number,
                        string.Join(" ", ordered.Select(w => w.Text)).Trim(),
                        ordered.Min(w => w.BoundingBox.Left),
                        ordered.Max(w => w.BoundingBox.Right),
                        ls.Count(l => HasStyle(l, "italic", "oblique")) / (double)ls.Count,
                        ls.Count(l => HasStyle(l, "bold", "black")) / (double)ls.Count));
                }
                current.Clear();
            }

            foreach (var w in words)
            {
                var y = w.Letters[0].StartBaseLine.Y;
                if (current.Count > 0 && Math.Abs(y - lineY) > SameLineTolerance) Flush();
                if (current.Count == 0) lineY = y;
                current.Add(w);
            }
            Flush();
        }
        return result;
    }

    private static bool HasStyle(Letter l, params string[] needles) =>
        l.FontName is { } f && needles.Any(n => f.Contains(n, StringComparison.OrdinalIgnoreCase));
}
