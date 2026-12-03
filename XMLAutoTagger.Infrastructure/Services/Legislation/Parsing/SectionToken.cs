using System.Text.RegularExpressions;
using XMLAutoTagger.Infrastructure.Services.Legislation.Models;

namespace XMLAutoTagger.Infrastructure.Services.Legislation.Parsing;

public static class SectionToken
{
    private static readonly Regex Single = new(@"^\*?(\d+)([A-Za-z]{0,2})\.$", RegexOptions.Compiled);
    private static readonly Regex Range = new(@"^(\d+)\s*[—–-]\s*(\d+)\.$", RegexOptions.Compiled);

    /// <summary>Recognises "5a.", "*83.", "151—157." at the start of a line.</summary>
    public static bool TryParse(PdfLine line, out string token, out int consumed, out string number)
    {
        token = ""; consumed = 0; number = "";
        int limit = Math.Min(4, line.Words.Count);
        for (int k = 1; k <= limit; k++)
        {
            var cand = string.Concat(line.Words.Take(k).Select(w => w.Text));
            var m = Single.Match(cand);
            if (m.Success)
            {
                token = cand.ToUpperInvariant(); consumed = k;
                number = m.Groups[1].Value + m.Groups[2].Value.ToUpperInvariant();
                return true;
            }
            m = Range.Match(cand);
            if (m.Success)
            {
                token = $"{m.Groups[1].Value} - {m.Groups[2].Value}."; consumed = k;
                number = $"{m.Groups[1].Value}-{m.Groups[2].Value}";
                return true;
            }
        }
        return false;
    }

    public static int NumericPart(string number)
    {
        var m = Regex.Match(number, @"^\d+");
        return m.Success ? int.Parse(m.Value) : 0;
    }
}
