using System.Text.RegularExpressions;
using System.Xml.Linq;
using XMLAutoTagger.Infrastructure.Services.GazetteTagging.Services;

namespace XMLAutoTagger.Infrastructure.Services.StateLegislation;

public sealed record StateDocument(TaggedDocument Document, XElement Legislation, string Code,
    string Kind, string Language, int? Year)
{
    public static readonly IReadOnlyDictionary<string, string> States = new Dictionary<string, string>
    {
        ["J"]="Johor", ["K"]="Kedah", ["D"]="Kelantan", ["M"]="Melaka",
        ["N"]="Negeri Sembilan", ["C"]="Pahang", ["A"]="Perak", ["R"]="Perlis",
        ["P"]="Pulau Pinang", ["S"]="Sabah", ["Q"]="Sarawak", ["B"]="Selangor", ["T"]="Terengganu"
    };

    public static readonly IReadOnlyDictionary<string, string> Types = new Dictionary<string, string>
    {
        ["STATEENACTMENT"]="Enactment", ["STATEAMENDING"]="Enactment Enhancement",
        ["STATECONSTITUTION"]="Constitution", ["STATESUBSIDIARY"]="Subsidiary"
    };

    public static StateDocument Validate(TaggedDocument doc, string selected, string kind, string language,
        IReadOnlyList<string> extractedLines)
    {
        var root = XElement.Parse(doc.Xml, LoadOptions.PreserveWhitespace);
        var leg = root.Element("LEGISLATION");
        var match = Regex.Match(root.Name.LocalName, @"^MY_([A-Z])([EM])_(SOA|SOB)_(\d{4}|)_([A-Z]*\d+)$");
        if (!match.Success || leg == null || kind is not ("STATEENACTMENT" or "STATEAMENDING")
            || (string?)leg.Attribute("LEVEL") != kind
            || match.Groups[3].Value != (kind == "STATEAMENDING" ? "SOB" : "SOA"))
            throw new InvalidDataException("The PDF does not match the selected state document type.");
        if (!States.ContainsKey(selected) || language is not ("ENGLISH" or "MALAY")
            || (string?)leg.Element("LANGUAGE") != language || match.Groups[2].Value != language[..1])
            throw new InvalidDataException("Check the selected state and language.");
        var detected = match.Groups[1].Value;
        var applied = leg.Element("STATEAPPLIED")?.Value;
        // The shared parser falls back to B when detection fails. Never silently
        // reassign a document to a different state from the selected jurisdiction.
        if (selected != detected || (!string.IsNullOrEmpty(applied) && applied != selected))
            throw new InvalidDataException("The PDF state could not be verified against your selection. Check the cover and preamble.");
        if (detected == "B" && string.IsNullOrEmpty(applied) &&
            !extractedLines.Any(l => Regex.IsMatch(l, @"\bSelangor\b", RegexOptions.IgnoreCase)))
            throw new InvalidDataException("Could not confirm Selangor in this PDF. Check the state on the cover.");
        if (language == "MALAY" && string.IsNullOrWhiteSpace(doc.Title))
        {
            // The shared parser keeps the Malay heading in the cover. Read only
            // uppercase title lines immediately following this instrument's header.
            var lines = extractedLines.Select(l => Regex.Replace(l, @"^p\d+ \| ", "").Trim());
            var heading = lines.SkipWhile(l => !l.Equals(doc.Number, StringComparison.OrdinalIgnoreCase))
                .Skip(1).Take(5).TakeWhile(l => l == l.ToUpperInvariant() && l.Any(char.IsLetter));
            var title = "";
            foreach (var part in heading)
            {
                title = (title + " " + part).Trim();
                var end = Regex.Match(title, @"\b(\d{4})$");
                if (!end.Success || !title.Contains("ENAKMEN")) continue;
                doc.Title = title;
                leg.SetElementValue("TITLE", title);
                if (match.Groups[4].Length == 0)
                {
                    root.Name = root.Name.LocalName.Replace("__", "_" + end.Value + "_");
                    doc.FileName = root.Name.LocalName + ".xml";
                }
                doc.Xml = root.ToString(SaveOptions.DisableFormatting);
                break;
            }
        }
        if (!leg.Elements("SECTION").Any())
            throw new InvalidDataException("No sections were extracted. Check the PDF before saving.");
        int? year = int.TryParse(root.Name.LocalName.Split('_')[3], out var y) ? y : null;
        if (year == null) doc.Warnings.Add("The document year was not detected.");
        return new(doc, leg, selected, kind, language, year);
    }
}
