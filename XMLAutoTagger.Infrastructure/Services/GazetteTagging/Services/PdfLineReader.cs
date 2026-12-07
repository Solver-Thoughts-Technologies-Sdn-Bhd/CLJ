using System.Text;
using System.Text.RegularExpressions;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace XMLAutoTagger.Infrastructure.Services.GazetteTagging.Services
{
    /// <summary>
    /// Shared PDF reading helpers: words -> lines, and lines -> paragraphs.
    /// </summary>
    internal static class PdfLineReader
    {
        // ---- Tunable thresholds for paragraph detection ----
        private const double ParagraphGapFactor = 1.4;   // gap > 1.4x normal line spacing => new paragraph
        private const double FontChangeRatio = 0.25;     // >25% font-size change => new block
        private const double IndentFactor = 1.0;         // indent > 1 x font size => new paragraph
        private const double ShortLineFactor = 3.0;      // line ends > 3 x font size before right edge => "short" line

        public static readonly Regex ListMarker =
            new(@"^\((?:\d+[A-Za-z]?|[a-z]{1,4})\)(?:\s|$)", RegexOptions.Compiled);

        private const string MonthNames =
            "January|Januari|February|Februari|March|Mac|April|May|Mei|June|Jun|July|Julai|August|Ogos|September|October|Oktober|November|December|Disember";

        // =====================================================================
        // PDF -> lines
        // =====================================================================
        //public static List<PdfLineStructure> ExtractLines(Stream pdfStream)
        public static List<PdfLineStructure> ExtractLines(Stream pdfStream, ITextRepairService repair)
        {
            var result = new List<PdfLineStructure>();

            using (PdfDocument document = PdfDocument.Open(pdfStream))
            {
                foreach (Page page in document.GetPages())
                {
                    var pageLines = GroupWordsIntoLines(page.GetWords());
                    double spacing = GetTypicalLineSpacing(pageLines);
                    double rightEdge = pageLines.Count > 0 ? pageLines.Max(l => l.MaxX) : 0;

                    foreach (var line in pageLines)
                    {
                        line.Text = repair.Repair(line.Text.Trim());
                        //line.Text = line.Text.Trim();
                        //line.Text = TextCleaner.Normalize(line.Text);// Text space trimming
                        if (line.Text.Length == 0) continue;

                        // Garbage from embedded logo/footer fonts (private-use characters)
                        if (line.Text.Any(c => c >= '\uDB80' && c <= '\uDBFF')) continue;

                        // Running headers / footers on subsequent pages (flagged, each parser decides what to do)
                        line.InMargin = page.Number > 1 && (line.MaxY > page.Height * 0.93 || line.MinY < page.Height * 0.07);

                        line.PageNumber = page.Number;
                        line.PageTypicalSpacing = spacing;
                        line.PageRightEdge = rightEdge;
                        result.Add(line);
                    }
                }
            }

            return result;
        }

        private sealed class WordInfo
        {
            public Word Word = null!;
            public double Baseline;
            public double Size;
        }

        /// <summary>
        /// Groups words into lines by their real text baseline (not the glyph bottom, which differs
        /// between "1." and "may" on the very same line) with a tolerance of ~30% of the font size.
        /// </summary>
        private static List<PdfLineStructure> GroupWordsIntoLines(IEnumerable<Word> words)
        {
            var infos = words
                .Where(w => !string.IsNullOrWhiteSpace(w.Text))
                .Select(w => new WordInfo
                {
                    Word = w,
                    Baseline = w.Letters.Count > 0 ? w.Letters.Average(l => l.StartBaseLine.Y) : w.BoundingBox.Bottom,
                    Size = w.Letters.Count > 0 ? w.Letters.Average(l => l.PointSize) : w.BoundingBox.Height
                })
                .OrderByDescending(x => x.Baseline)
                .ToList();

            var groups = new List<List<WordInfo>>();
            foreach (var info in infos)
            {
                var last = groups.Count > 0 ? groups[^1] : null;
                double tolerance = Math.Max(1.0, info.Size * 0.3);

                if (last != null && Math.Abs(last[0].Baseline - info.Baseline) <= tolerance)
                    last.Add(info);
                else
                    groups.Add(new List<WordInfo> { info });
            }

            var lineStructures = new List<PdfLineStructure>();
            foreach (var group in groups)
            {
                var ordered = group.OrderBy(x => x.Word.BoundingBox.Left).ToList();

                lineStructures.Add(new PdfLineStructure
                {
                    Text = string.Join(" ", ordered.Select(x => x.Word.Text)),
                    MaxY = ordered.Max(x => x.Word.BoundingBox.Top),
                    MinY = ordered.Min(x => x.Word.BoundingBox.Bottom),
                    MinX = ordered.Min(x => x.Word.BoundingBox.Left),
                    MaxX = ordered.Max(x => x.Word.BoundingBox.Right),
                    Baseline = ordered.Average(x => x.Baseline),
                    AverageFontSize = ordered.Average(x => x.Size)
                });
            }

            return lineStructures;
        }

        private static double GetTypicalLineSpacing(List<PdfLineStructure> lines)
        {
            var gaps = new List<double>();
            for (int i = 1; i < lines.Count; i++)
            {
                double gap = lines[i - 1].Baseline - lines[i].Baseline;
                if (gap > 0 && gap < lines[i].AverageFontSize * 3) gaps.Add(gap);
            }

            if (gaps.Count == 0) return 0;
            gaps.Sort();
            return gaps[gaps.Count / 2];
        }

        // =====================================================================
        // Lines -> paragraphs
        // =====================================================================
        public static bool StartsNewBlock(PdfLineStructure prev, PdfLineStructure cur)
        {
            // (1), (2), (a), (b) ... always open a new paragraph
            if (ListMarker.IsMatch(cur.Text)) return true;

            double fontSize = Math.Max(prev.AverageFontSize, cur.AverageFontSize);

            // Font size changed noticeably
            if (fontSize > 0 && Math.Abs(prev.AverageFontSize - cur.AverageFontSize) > fontSize * FontChangeRatio) return true;

            // A definition such as “company” means ... starts a new paragraph after a finished one
            if ((cur.Text[0] == '“' || cur.Text[0] == '"')
                && (prev.Text.TrimEnd().EndsWith(".") || prev.Text.TrimEnd().EndsWith(";") || prev.Text.TrimEnd().EndsWith("—")))
                return true;

            // Page break: continue only if the previous line did not finish a sentence
            if (prev.PageNumber != cur.PageNumber)
                return EndsSentence(prev.Text) && char.IsUpper(cur.Text[0]);

            // Bigger vertical gap than the normal line spacing
            double spacing = cur.PageTypicalSpacing > 0 ? cur.PageTypicalSpacing : fontSize * 1.2;
            if (prev.Baseline - cur.Baseline > spacing * ParagraphGapFactor) return true;

            // First-line indent (not after "(a)" / "2." lines, whose wrapped lines are normally indented)
            if (!prev.IsSectionStart && !ListMarker.IsMatch(prev.Text) && cur.MinX - prev.MinX > fontSize * IndentFactor)
                return true;

            // Short previous line that ends a sentence
            if (prev.MaxX < cur.PageRightEdge - fontSize * ShortLineFactor && EndsSentence(prev.Text)) return true;

            return false;
        }

        /// <summary>Joins lines with a space and repairs words hyphenated across a line break.</summary>
        public static string MergeLines(List<PdfLineStructure> block)
        {
            var sb = new StringBuilder();

            foreach (var line in block)
            {
                string text = line.Text;
                if (sb.Length == 0)
                {
                    sb.Append(text);
                }
                else if (sb[^1] == '-' && sb.Length > 1 && char.IsLetter(sb[^2]) && char.IsLower(text[0]))
                {
                    sb.Length--;
                    sb.Append(text);
                }
                else
                {
                    sb.Append(' ').Append(text);
                }
            }

            return sb.ToString();
        }

        public static bool EndsSentence(string text)
        {
            string t = text.TrimEnd();
            return t.EndsWith(".") || t.EndsWith("!") || t.EndsWith("?") || t.EndsWith(":")
                || t.EndsWith(".\"") || t.EndsWith(".”");
        }

        public static string Normalize(string s) => Regex.Replace(s, @"\s+", " ").Trim();

        /// <summary>
        /// Finds the label and returns the first "d Month yyyy" date that appears before the next label.
        /// Returns "" when the PDF leaves it blank.
        /// </summary>
        public static string ExtractDateAfter(string text, string label)
        {
            int i = text.IndexOf(label, StringComparison.OrdinalIgnoreCase);
            if (i < 0) return string.Empty;

            string segment = text.Substring(i + label.Length);
            int end = segment.Length;
            foreach (var stop in new[] { "Date of ", "Tarikh ", "This PDF Printed", "LAWS OF MALAYSIA", "Publisher", "Hakcipta", "All rights" })
            {
                int j = segment.IndexOf(stop, StringComparison.OrdinalIgnoreCase);
                if (j >= 0 && j < end) end = j;
            }

            var m = Regex.Match(segment.Substring(0, end), $@"\d{{1,2}}\s+(?:{MonthNames})\s+\d{{4}}", RegexOptions.IgnoreCase);
            return m.Success ? Normalize(m.Value) : string.Empty;
        }

        public static string FindDate(string text)
        {
            var m = Regex.Match(text, $@"\d{{1,2}}\s+(?:{MonthNames})\s+\d{{4}}", RegexOptions.IgnoreCase);
            return m.Success ? Normalize(m.Value) : string.Empty;
        }
    }
}
