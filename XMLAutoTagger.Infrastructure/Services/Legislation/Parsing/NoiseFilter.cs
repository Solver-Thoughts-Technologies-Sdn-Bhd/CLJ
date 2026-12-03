using System.Text.RegularExpressions;
using XMLAutoTagger.Infrastructure.Services.Legislation.Models;

namespace XMLAutoTagger.Infrastructure.Services.Legislation.Parsing;

/// <summary>Removes running headers / footers / page numbers (only inside the top/bottom page margin).</summary>
public static class NoiseFilter
{
    public static List<PdfLine> Strip(IEnumerable<PdfLine> lines, ConversionOptions o)
    {
        var act = Regex.Escape(o.ActNumberText);
        var name = Regex.Escape(o.ActShortName);
        var patterns = new[]
        {
            new Regex($@"^\d+\s+Laws of Malaysia(\s+{act})?$", RegexOptions.IgnoreCase),
            new Regex($@"^Laws of Malaysia(\s+{act})?$", RegexOptions.IgnoreCase),
            new Regex($@"^\d+\s+{act}$", RegexOptions.IgnoreCase),
            new Regex($@"^{name}(\s+{act})?(\s+\d+)?$", RegexOptions.IgnoreCase),
            new Regex(@"^\d{1,4}$"),
        };
        return lines.Where(l =>
        {
            if (!l.InMarginZone(o.MarginZone)) return true;
            var t = l.Text.Trim();
            return !patterns.Any(p => p.IsMatch(t));
        }).ToList();
    }
}
