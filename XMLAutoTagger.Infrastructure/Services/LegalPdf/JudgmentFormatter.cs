using System.Text.RegularExpressions;
using System.Xml.Linq;
using XMLAutoTagger.Infrastructure.Services.LegalPdf.Models;

namespace XMLAutoTagger.Infrastructure.Services.LegalPdf;

/// <summary>Sample-oriented structural parser. Joins pages before detecting legal paragraphs,
/// so a page break cannot terminate a paragraph or quotation.</summary>
public class JudgmentFormatter
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(2);
    private static Match M(string text, string pattern) => Regex.Match(text, pattern,
        RegexOptions.Multiline | RegexOptions.IgnoreCase, Timeout);
    private static string Clean(string text) => MetadataExtractor.Clean(Regex.Replace(text,
        @"(?<=\p{L})-[ \t]*\n[ \t]*(?=\p{L})", "-", RegexOptions.None, Timeout));
    private static XElement Center(string text, string margin, bool bold = true) =>
        new("p", new XAttribute("align", "center"),
            new XAttribute("style", $"margin-top: {margin.Split(',')[0]}; margin-bottom: {margin.Split(',')[1]}"),
            bold ? new XElement("b", text) : text);

    public XElement Format(CaseMetadata metadata, IReadOnlyList<string> pages)
    {
        var judgment = new XElement("JUDGEMENT");
        var text = string.Join("\n", pages);
        var title = M(text, @"^\s*(?:GROUNDS OF JUDG(?:MENT|EMENT)|ALASAN PENGHAKIMAN)\s*$");
        var firstParagraph = M(text, @"^\s*\[1\]\s*");
        // Unknown templates: preserve text instead of silently discarding it.
        var bodyStart = title.Success ? title.Index + title.Length : 0;
        if (title.Success || firstParagraph.Success)
        {
            var opening = title.Success ? text[..title.Index] : text[..firstParagraph.Index];
            foreach (var line in opening.Split('\n').Select(s => s.Trim()).Where(s => s.Length > 0))
            {
                if (line.StartsWith("BETWEEN", StringComparison.OrdinalIgnoreCase)) break;
                if (Regex.IsMatch(line, @"^(?:IN THE |\(.*DIVISION\)|(?:SUIT|CASE|CIVIL SUIT|APPEAL|PETITION|GUAMAN|RAYUAN)\s+(?:NO|NUMBER))", RegexOptions.IgnoreCase, Timeout))
                {
                    var isCase = metadata.CaseNumber.Length > 0 && line.Contains(metadata.CaseNumber);
                    judgment.Add(Center(isCase ? "[" + line.Trim('[', ']') + "]" : line,
                        isCase ? "0,20" : judgment.HasElements ? "0,0" : "20,0"));
                }
            }
            judgment.Add(PartyTable(metadata.Parties));
            if (title.Success) judgment.Add(Center(Clean(title.Value), "20,20"));
            else
            {
                bodyStart = firstParagraph.Index;
                metadata.Warnings.Add("Judgment heading not found; body begins at paragraph [1]. Check opening headings manually.");
            }
        }
        else metadata.Warnings.Add("Unrecognized judgment structure; text preserved without a generated party table. Manual tagging review required.");

        var body = text[bodyStart..];
        // The signature block is not part of paragraph [23]; counsel is headnote-only.
        var dated = M(body, @"^\s*Dated\s*:?\s*\d{1,2}\s+[A-Za-z]+\s+\d{4}");
        var counsel = M(body, @"^\s*Counsel\s*:");
        var end = dated.Success ? dated.Index : counsel.Success ? counsel.Index : body.Length;
        FormatBody(judgment, body[..end]);
        if (dated.Success)
        {
            var date = Clean(dated.Value);
            date = Regex.Replace(date, @"^Dated\s*:?\s*", "", RegexOptions.IgnoreCase, Timeout);
            judgment.Add(new XElement("p", new XElement("b", "Dated:"), " " + date));
            var signature = body[(dated.Index + dated.Length)..];
            var counselInSignature = M(signature, @"^\s*Counsel\s*:");
            if (counselInSignature.Success) signature = signature[..counselInSignature.Index];
            var signatureLines = signature.Split('\n').Select(s => s.Trim()).Where(s => s.Length > 0).ToList();
            for (var i = 0; i < signatureLines.Count; i++)
            {
                var line = signatureLines[i];
                if (i == 0) line = "(" + line.Trim('(', ')') + ")";
                judgment.Add(Center(line, i == 0 ? "20,0" : i == signatureLines.Count - 1 ? "0,20" : "0,0", i == 0));
            }
        }
        return judgment;
    }

    public static XElement PartyTable(IReadOnlyList<Party> parties)
    {
        var tbody = new XElement("tbody");
        void Separator(string label) => tbody.Add(new XElement("tr",
            new XElement("td", new XAttribute("align", "center"), new XAttribute("colspan", "2"),
                new XAttribute("valign", "top"), new XElement("p", new XElement("b", label)))));
        if (parties.Count > 0) Separator("BETWEEN");
        foreach (var group in parties.GroupBy(p => p.Role))
        {
            if (tbody.Elements("tr").Count() > 1) Separator("AND");
            var list = group.ToList();
            var names = new XElement("td", new XAttribute("align", "left"), new XAttribute("valign", "top"));
            for (var i = 0; i < list.Count; i++)
            {
                names.Add(new XElement("p", new XAttribute("style", "margin-top: 20; margin-bottom: 0"),
                    new XElement("b", (list.Count > 1 ? $"{i + 1}. " : "") + list[i].Name)));
                if (list[i].CompanyNumber.Length > 0)
                    names.Add(new XElement("p", new XAttribute("style", "margin-top: 0; margin-bottom: 20"),
                        "(Company No.: " + list[i].CompanyNumber + ")"));
            }
            tbody.Add(new XElement("tr", names,
                new XElement("td", new XAttribute("align", "right"), new XAttribute("valign", "bottom"),
                    new XElement("p", new XElement("b", "... " + group.Key + (list.Count > 1 ? "S" : ""))))));
        }
        return new XElement("TITLEPARTY", new XElement("table", new XAttribute("align", "center"),
            new XAttribute("border", "0"), new XAttribute("cellpadding", "0"), new XAttribute("cellspacing", "0"),
            new XAttribute("style", "border-collapse: collapse"), new XAttribute("bordercolor", "#111111"), tbody));
    }

    private static void FormatBody(XElement judgment, string body)
    {
        // A legal paragraph, heading, list item, quotation or emphasis note starts a new block.
        // Only line-leading markers are structural: [46] inside a case citation must stay inline.
        var starts = Regex.Matches(body,
            @"^[ \t]*(?:\[\d+\](?=\s)|[A-Z]\.\s+(?=[A-Z])|[a-z]\.\s+|\((?:[a-z]|[ivxlcdm]+)\)\s+|[“""](?=\S)|\(emphasis added\)|[….]{1,3}\s*$)",
            RegexOptions.Multiline, Timeout).Select(m => m.Index).ToList();
        if (starts.Count == 0 || starts[0] > 0) starts.Insert(0, 0);
        starts.Add(body.Length);
        var stack = new List<XElement> { judgment };
        bool quoted = false;
        void Level(int level)
        {
            while (stack.Count > level + 1) stack.RemoveAt(stack.Count - 1);
            while (stack.Count <= level)
            {
                var block = new XElement("blockquote"); stack[^1].Add(block); stack.Add(block);
            }
        }
        for (var n = 0; n < starts.Count - 1; n++)
        {
            var text = Clean(body[starts[n]..starts[n + 1]]);
            if (text.Length == 0) continue;
            var numbered = LegalKeywordCatalog.For("en").ParagraphNumber.Match(text);
            // Case-sensitive: lowercase a./b./c. are list items, not section headings.
            var heading = Regex.Match(text, @"^[A-Z]\.\s+[A-Z]", RegexOptions.None, Timeout);
            var letterList = M(text, @"^[a-z]\.\s+");
            var parenthesisList = M(text, @"^\((?<label>[a-z]|[ivxlcdm]+)\)\s+");
            var quoteStart = text.StartsWith('“') || text.StartsWith('"');
            var emphasis = text.Equals("(emphasis added)", StringComparison.OrdinalIgnoreCase);
            var ellipsis = Regex.IsMatch(text, @"^[….]+$", RegexOptions.None, Timeout);
            if (numbered.Success || heading.Success) { Level(0); quoted = false; }
            else if (quoteStart) { quoted = true; Level(1); }
            else if (letterList.Success) { Level(1); quoted = false; }
            else if (parenthesisList.Success)
            {
                var label = parenthesisList.Groups["label"].Value;
                Level(Regex.IsMatch(label, @"^[ivxlcdm]+$", RegexOptions.None, Timeout) ? 3 : 2);
            }
            else if (emphasis) { Level(1); quoted = false; }
            else if (ellipsis) Level(2);
            var p = new XElement("p");
            if (numbered.Success) p.Add(new XElement("b", numbered.Value.Trim()), " " + text[numbered.Length..]);
            else if (heading.Success) p.Add(new XElement("b", text));
            else if (quoted && !ellipsis) p.Add(new XElement("i", text));
            else p.Add(text);
            stack[^1].Add(p);
            if (emphasis) Level(0);
        }
    }
}
