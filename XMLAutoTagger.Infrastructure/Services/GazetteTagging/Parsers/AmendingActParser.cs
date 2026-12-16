using System.Text;
using System.Text.RegularExpressions;
using XMLAutoTagger.Infrastructure.Services.GazetteTagging.Services;

namespace XMLAutoTagger.Infrastructure.Services.GazetteTagging.Parsers
{
    /// <summary>
    /// Amending parser supporting:
    /// 1) State Amending Enactments ("Enactment A88" / "Enakmen A88" -> MY_{state}E_SOB_{year}_A88)
    /// 2) Federal Amending Acts ("Act A1633" / "Akta A1633" -> MY_FS_ACT_{year}_A1633) with include/delete/substitute tagging.
    /// </summary>
    public sealed class AmendingActParser : IDocumentParser
    {
        private readonly PrincipalActRegistry _registry;

        private static readonly Regex FederalActKey = new(@"^(?:Act|Akta)\s+(?<no>A\d+)$", RegexOptions.IgnoreCase);
        private static readonly Regex SectionStart = new(@"^(?<no>\d+[A-Z]?)\s?\.\s+(?<rest>\S.*)$");

        public AmendingActParser(PrincipalActRegistry registry)
        {
            _registry = registry;
        }

        public DocumentKind Kind => DocumentKind.AmendingAct;

        public bool IsImplemented => true;

        public ValidationResult Validate(List<PdfLineStructure> lines, DocLanguage language)
        {
            var result = new ValidationResult();
            var body = lines.Where(l => !l.InMargin).ToList();

            bool isFederalAmending = body.Any(l => FederalActKey.IsMatch(l.Text));
            if (isFederalAmending)
            {
                bool hasEn = body.Any(l => Regex.IsMatch(l.Text, @"^Act\s+A\d+$", RegexOptions.IgnoreCase) ||
                                           Regex.IsMatch(l.Text, @"^An\s+Act\s+to\s+amend\b", RegexOptions.IgnoreCase));
                bool hasMs = body.Any(l => Regex.IsMatch(l.Text, @"^Akta\s+A\d+$", RegexOptions.IgnoreCase) ||
                                           Regex.IsMatch(l.Text, @"^Suatu\s+Akta\s+untuk\s+meminda\b", RegexOptions.IgnoreCase));
                if (language == DocLanguage.English && !hasEn)
                    result.Errors.Add("English was selected but only the Malay version (\"Akta A...\") was found. Select Malay.");
                if (language == DocLanguage.Malay && !hasMs)
                    result.Errors.Add("Malay was selected but only the English version (\"Act A...\") was found. Select English.");
                return result;
            }

            if (!body.Any(l => EnactmentParser.IsKeyLine(l.Text)))
            {
                result.Errors.Add("No amending header (\"Enactment A88\" / \"Act A1633\") was found - this does not look like an amending enactment or Act.");
                return result;
            }

            bool hasEnglish = body.Any(l => Regex.IsMatch(l.Text, @"^Enactment\s+([a-zA-Z]+\d+|\d+)$", RegexOptions.IgnoreCase));
            bool hasMalay = body.Any(l => Regex.IsMatch(l.Text, @"^Enakmen\s+([a-zA-Z]+\d+|\d+)$", RegexOptions.IgnoreCase));

            if (language == DocLanguage.English && !hasEnglish)
                result.Errors.Add("English was selected but only the Malay version (\"Enakmen A88\") was found. Select Malay.");
            if (language == DocLanguage.Malay && !hasMalay)
                result.Errors.Add("Malay was selected but only the English version (\"Enactment A88\") was found. Select English.");

            return result;
        }

        public void Parse(List<PdfLineStructure> lines, PdfTaggingResult result, DocLanguage language)
        {
            var body = lines.Where(l => !l.InMargin).ToList();
            if (body.Any(l => FederalActKey.IsMatch(l.Text)))
            {
                ParseFederalAmendingAct(body, result, language);
                return;
            }

            new EnactmentParser(_registry).Parse(lines, result, language);

            if (result.Documents.Count == 0)
                result.Notes.Add($"No {language} amending enactment was found in this PDF.");
        }

        private void ParseFederalAmendingAct(List<PdfLineStructure> body, PdfTaggingResult result, DocLanguage language)
        {
            var actKeyLine = body.FirstOrDefault(l =>
                language == DocLanguage.Malay
                    ? Regex.IsMatch(l.Text, @"^Akta\s+A\d+$", RegexOptions.IgnoreCase)
                    : Regex.IsMatch(l.Text, @"^Act\s+A\d+$", RegexOptions.IgnoreCase))
                ?? body.First(l => FederalActKey.IsMatch(l.Text));

            var keyMatch = FederalActKey.Match(actKeyLine.Text);
            string actNoOnly = keyMatch.Groups["no"].Value.ToUpperInvariant(); // e.g. A1633
            string numberLabel = language == DocLanguage.Malay ? $"Akta {actNoOnly}" : $"Act {actNoOnly}";

            string title = body
                .SkipWhile(l => l != actKeyLine)
                .Skip(1)
                .Select(l => l.Text.Trim())
                .FirstOrDefault(t => t.Length > 3 && !Regex.IsMatch(t, @"^(LAWS OF MALAYSIA|UNDANG-UNDANG MALAYSIA)$", RegexOptions.IgnoreCase))
                ?? $"{numberLabel}";

            var yearMatch = Regex.Match(title, @"\b(\d{4})\b");
            string year = yearMatch.Success ? yearMatch.Groups[1].Value : DateTime.UtcNow.Year.ToString();
            string prefix = language == DocLanguage.Malay ? "MY_BM_ACT" : "MY_FS_ACT";
            string rootName = $"{prefix}_{year}_{actNoOnly}";

            var preambleLines = body
                .Where(l => Regex.IsMatch(l.Text, @"\b(An\s+Act\s+to\s+amend|Suatu\s+Akta\s+untuk\s+meminda|ENACTED\s+by\s+the\s+Parliament|DIPERBUAT\s+oleh\s+Parlimen)\b", RegexOptions.IgnoreCase))
                .Select(l => l.Text.Trim())
                .ToList();
            string preambleText = string.Join(" ", preambleLines);

            string principalDfn = "", principalNo = "", principalTitle = "";
            var actTitleMatch = Regex.Match(preambleText, @"(?:to\s+amend\s+the|untuk\s+meminda)\s+(?<t>.+?)(?:\.|\[|$)", RegexOptions.IgnoreCase);
            if (actTitleMatch.Success)
            {
                principalTitle = actTitleMatch.Groups["t"].Value.Trim();
                var info = _registry.Find(principalTitle);
                if (info != null)
                {
                    principalDfn = info.Dfn;
                    principalNo = info.No;
                    principalTitle = info.Title;
                }
            }

            // Parse sections and detect include/delete/substitute amendment actions
            var sections = new List<(string No, string Title, List<string> Paragraphs)>();
            (string No, string Title, List<string> Paragraphs)? curSec = null;

            foreach (var l in body)
            {
                var sm = SectionStart.Match(l.Text);
                if (sm.Success)
                {
                    if (curSec.HasValue) sections.Add(curSec.Value);
                    curSec = (sm.Groups["no"].Value + ".", sm.Groups["rest"].Value.Trim(), new List<string>());
                }
                else if (curSec.HasValue)
                {
                    curSec.Value.Paragraphs.Add(l.Text.Trim());
                }
            }
            if (curSec.HasValue) sections.Add(curSec.Value);

            var sb = new StringBuilder();
            sb.AppendLine($"<{rootName}>");
            sb.AppendLine("  <WEBSITELIST>CLJLAW,CLJPRIME</WEBSITELIST>");
            sb.AppendLine("  <LEGISLATION LEVEL=\"FEDERALAMENDING\">");
            sb.AppendLine("    <TYPE>ACT</TYPE>");
            sb.AppendLine("    <SUBJECT/>");
            sb.AppendLine("    <CATEGORY>CLJCOM</CATEGORY>");
            sb.AppendLine("    <COUNTRY>MALAYSIA</COUNTRY>");
            sb.AppendLine($"    <LANGUAGE>{(language == DocLanguage.Malay ? "MALAY" : "ENGLISH")}</LANGUAGE>");
            sb.AppendLine($"    <NUMBER>{EscapeXml(numberLabel)}</NUMBER>");
            sb.AppendLine($"    <TITLE>{EscapeXml(title)}</TITLE>");
            sb.AppendLine($"    <PRINCIPALACTDFN>{EscapeXml(principalDfn)}</PRINCIPALACTDFN>");
            sb.AppendLine($"    <PRINCIPALACTNO>{EscapeXml(principalNo)}</PRINCIPALACTNO>");
            sb.AppendLine($"    <PRINCIPALACTTITLE>{EscapeXml(principalTitle)}</PRINCIPALACTTITLE>");
            sb.AppendLine("    <PREAMBLE>");
            foreach (var pl in preambleLines)
                sb.AppendLine($"      <p>{EscapeXml(pl)}</p>");
            sb.AppendLine("    </PREAMBLE>");

            foreach (var sec in sections)
            {
                sb.AppendLine("    <SECTION>");
                sb.AppendLine($"      <p><b><SNO>{EscapeXml(sec.No)}</SNO> <ST>{EscapeXml(sec.Title)}</ST></b></p>");
                string combined = $"{sec.Title} {string.Join(" ", sec.Paragraphs)}";
                string? action = DetectAmendmentAction(combined);
                if (action != null)
                {
                    string target = ExtractAmendmentTarget(combined);
                    sb.AppendLine($"      <AMENDMENT action=\"{action}\" target=\"{EscapeXml(target)}\">");
                    foreach (var p in sec.Paragraphs)
                        sb.AppendLine($"        <p>{EscapeXml(p)}</p>");
                    sb.AppendLine("      </AMENDMENT>");
                }
                else
                {
                    foreach (var p in sec.Paragraphs)
                        sb.AppendLine($"      <p>{EscapeXml(p)}</p>");
                }
                sb.AppendLine("    </SECTION>");
            }

            sb.AppendLine("  </LEGISLATION>");
            sb.AppendLine($"</{rootName}>");

            result.Documents.Add(new TaggedDocument
            {
                Number = numberLabel,
                Title = title,
                FileName = $"{rootName}.xml",
                Xml = sb.ToString()
            });
        }

        private static string? DetectAmendmentAction(string text)
        {
            if (Regex.IsMatch(text, @"\b(delet(?:e|ed|ing|ion)|omitted|repeal(?:ed|ing)?|pemansuhan|dipotong)\b", RegexOptions.IgnoreCase))
                return "delete";
            if (Regex.IsMatch(text, @"\b(insert(?:ed|ing|ion)?|new\s+section|includ(?:e|ed|ing)|dimasukkan|seksyen\s+baharu)\b", RegexOptions.IgnoreCase))
                return "include";
            if (Regex.IsMatch(text, @"\b(substitut(?:e|ed|ing|ion)|amend(?:ed|ment)|digantikan|dipinda)\b", RegexOptions.IgnoreCase))
                return "substitute";
            return null;
        }

        private static string ExtractAmendmentTarget(string text)
        {
            var m = Regex.Match(text, @"\b(?:section|seksyen)\s+(?<t>\d+[A-Z]?(?:\(\d+\))?)", RegexOptions.IgnoreCase);
            return m.Success ? $"section {m.Groups["t"].Value}" : "";
        }

        private static string EscapeXml(string s) =>
            Regex.Replace(s ?? "", @"[\x00-\x08\x0B\x0C\x0E-\x1F]", "")
                .Replace("&", "&amp;")
                .Replace("<", "&lt;")
                .Replace(">", "&gt;")
                .Replace("\"", "&quot;");
    }
}
