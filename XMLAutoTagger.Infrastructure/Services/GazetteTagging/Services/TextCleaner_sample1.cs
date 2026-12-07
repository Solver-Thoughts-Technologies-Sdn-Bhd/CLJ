using System.Text.RegularExpressions;

namespace XMLAutoTagger.Infrastructure.Services.GazetteTagging.Services
{
    /// <summary>Repairs spacing damage in scanned/OCR text lines. Call it once per line.</summary>
    public static class TextCleaner
    {
        // 1. a run of 4+ single characters separated by spaces:  "J a n u a r i 1 9 9 8"
        private static readonly Regex SpacedRun =
            new(@"(?<!\S)(?:[A-Za-z0-9]\s){3,}[A-Za-z0-9](?!\S)", RegexOptions.Compiled);

        // after joining, put the spaces back where case or digits change: "lhbJanuari1998" -> "lhb Januari 1998"
        private static readonly Regex SplitPoints =
            new(@"(?<=[a-z])(?=[A-Z])|(?<=[A-Za-z])(?=\d)|(?<=\d)(?=[A-Za-z])", RegexOptions.Compiled);

        // 2. words/phrases that must be repaired even when broken: "TAM BAHAN", "PER UND ANG AN"
        //    Add every word you meet in the scanned covers here (the canonical spelling is what you get back).
        private static readonly string[] KnownPhrases =
        {
            "PUBLISHED BY AUTHORITY", "DITERBITKAN DENGAN KUASA", "GOVERNMENT GAZETTE", "Warta Kerajaan",
            "TAMBAHAN", "PERUNDANGAN",
            "Januari", "Februari", "April", "Julai", "Ogos", "September", "Oktober", "November", "Disember"
        };

        // letters of the phrase with optional spaces between them, never inside a longer word
        private static readonly (Regex Pattern, string Canonical)[] Known = KnownPhrases
            .Select(p => (new Regex(
                @"(?<![A-Za-z])" + string.Join(@"\s*", p.Replace(" ", "").Select(c => Regex.Escape(c.ToString()))) + @"(?![A-Za-z])",
                RegexOptions.IgnoreCase | RegexOptions.Compiled), p))
            .ToArray();

        // 3. "P . U . (B)" -> "P.U. (B)"      and      "( B )" -> "(B)"
        private static readonly Regex PuAbbreviation = new(@"\bP\s*\.\s*U\s*\.", RegexOptions.Compiled);
        private static readonly Regex SpacedBracket = new(@"\(\s*([A-Za-z])\s*\)", RegexOptions.Compiled);

        // 4. OCR reads the "1" of "1hb" as l or I
        private static readonly Regex OcrOneHb = new(@"(?<!\S)[lI](?=hb(?!\S))", RegexOptions.Compiled);

        public static string Normalize(string line)
        {
            string text = line.Trim();

            // rule 1 only for lines that are mostly single characters (protects "A – B = C", "Schedule 1 2 3")
            var tokens = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            int single = tokens.Count(t => t.Length == 1 && char.IsLetterOrDigit(t[0]));
            if (tokens.Length >= 5 && single / (double)tokens.Length >= 0.6)
                text = SpacedRun.Replace(text, m => SplitPoints.Replace(Regex.Replace(m.Value, @"\s+", ""), " "));

            foreach (var (pattern, canonical) in Known) text = pattern.Replace(text, canonical);

            text = PuAbbreviation.Replace(text, "P.U.");
            text = SpacedBracket.Replace(text, "($1)");
            text = OcrOneHb.Replace(text, "1");

            return Regex.Replace(text, @"\s{2,}", " ");
        }
    }
}