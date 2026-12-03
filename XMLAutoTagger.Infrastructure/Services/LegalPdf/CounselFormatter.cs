using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace XMLAutoTagger.Infrastructure.Services.LegalPdf;

public static class CounselFormatter
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(2);
    private static XElement BahasaCounsel(string counsel)
    {
        var result = new XElement("COUNSEL");
        var matches = Regex.Matches(counsel,
            @"(?:^|\n)\s*(?:\d+\.\s*)?Bagi\s+Pihak\s+(?<role>Plaintif|Defendan|Perayu|Responden)\s*:?\s*(?<text>[\s\S]*?)(?=(?:^|\n)\s*(?:\d+\.\s*)?Bagi\s+Pihak|\z)",
            RegexOptions.IgnoreCase | RegexOptions.Multiline, Timeout);
        if(matches.Count==0 && !string.IsNullOrWhiteSpace(counsel)) result.Add(new XElement("p",new XElement("i",MetadataExtractor.Clean(counsel))));
        foreach(Match match in matches) {
            var text=MetadataExtractor.Clean(match.Groups["text"].Value).TrimStart(':',' ');
            text=Regex.Replace(text,@"\s*\(Wilayah Persekutuan[^)]*\)","",RegexOptions.IgnoreCase,Timeout);
            text=Regex.Replace(text,@"\s+(?:Tetuan|T/n)\s+","; T/n ",RegexOptions.IgnoreCase,Timeout);
            text=Regex.Replace(text,@"\s+dan\s+"," & ",RegexOptions.IgnoreCase,Timeout);
            result.Add(new XElement("p",new XElement("i","Bagi pihak "+match.Groups["role"].Value.ToLowerInvariant()+" - "+text)));
        }
        return result;
    }
    public static XElement Format(string counsel, string language = XMLAutoTagger.Infrastructure.Services.LegalPdf.Models.DocumentLanguages.English)
    {
        if(language == XMLAutoTagger.Infrastructure.Services.LegalPdf.Models.DocumentLanguages.BahasaMalaysia) return BahasaCounsel(counsel);
        var result = new XElement("COUNSEL");
        // Role labels must be at line starts, not appearances in counsel's prose.
        var matches = Regex.Matches(counsel,
            @"^\s*(?:For the\s+)?(?<role>Plaintiffs?|Defendants?|Appellants?|Respondents?|claimant|company)\s*[:\-]\s*(?<text>[\s\S]*?)(?=^\s*(?:For the\s+)?(?:Plaintiffs?|Defendants?|Appellants?|Respondents?|claimant|company)\s*[:\-]|\z)",
            RegexOptions.Multiline | RegexOptions.IgnoreCase, Timeout);
        if (matches.Count == 0)
        {
            if (!string.IsNullOrWhiteSpace(counsel)) result.Add(new XElement("p", new XElement("i", MetadataExtractor.Clean(counsel))));
            return result;
        }
        foreach (Match match in matches)
        {
            var text = MetadataExtractor.Clean(match.Groups["text"].Value);
            text = Regex.Replace(text, @"\s*\(together with\s+([^)]*)\)", " & $1", RegexOptions.IgnoreCase, Timeout);
            text = Regex.Replace(text, @"\s+of\s+(?:Messrs\.?|M/s)\s*", "; M/s ", RegexOptions.IgnoreCase, Timeout);
            result.Add(new XElement("p", new XElement("i", "For the " + match.Groups["role"].Value.ToLowerInvariant() + " - " + text)));
        }
        return result;
    }
}
