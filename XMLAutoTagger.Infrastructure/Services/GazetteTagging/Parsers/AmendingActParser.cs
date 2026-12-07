using XMLAutoTagger.Infrastructure.Services.GazetteTagging.Services;

namespace XMLAutoTagger.Infrastructure.Services.GazetteTagging.Parsers
{
    /// <summary>
    /// Amending - currently wired to the state-enactment layout that was built earlier ("Enactment A88" /
    /// "Enakmen A88", Royal assent page, numbered sections; sample MY_BE_SOB_2025_A88.xml). The extraction itself is
    /// still EnactmentParser; this class adds the selection-specific validation. Federal amending Acts have a
    /// different layout and will need their own rules (extend or replace this parser).
    /// </summary>
    public sealed class AmendingActParser : IDocumentParser
    {
        private readonly PrincipalActRegistry _registry;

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

            if (!body.Any(l => EnactmentParser.IsKeyLine(l.Text)))
            {
                result.Errors.Add("No enactment header (\"Enactment A88\" / \"Enakmen A88\") was found - this does not look like an amending enactment.");
                return result;
            }

            //bool hasEnglish = body.Any(l => System.Text.RegularExpressions.Regex.IsMatch(l.Text, @"^Enactment\s+A\d+$", System.Text.RegularExpressions.RegexOptions.IgnoreCase));
            bool hasEnglish = body.Any(l => System.Text.RegularExpressions.Regex.IsMatch(
                                        l.Text,
                                        @"^Enactment\s+([a-zA-Z]+\d+|\d+)$",
                                        System.Text.RegularExpressions.RegexOptions.IgnoreCase
                                    ));

            //bool hasMalay = body.Any(l => System.Text.RegularExpressions.Regex.IsMatch(l.Text, @"^Enakmen\s+A\d+$", System.Text.RegularExpressions.RegexOptions.IgnoreCase));
            bool hasMalay = body.Any(l => System.Text.RegularExpressions.Regex.IsMatch(
                                    l.Text,
                                    @"^Enakmen\s+([a-zA-Z]+\d+|\d+)$", 
                                    System.Text.RegularExpressions.RegexOptions.IgnoreCase));

            if (language == DocLanguage.English && !hasEnglish)
                result.Errors.Add("English was selected but only the Malay version (\"Enakmen A88\") was found. Select Malay.");
            if (language == DocLanguage.Malay && !hasMalay)
                result.Errors.Add("Malay was selected but only the English version (\"Enactment A88\") was found. Select English.");

            return result;
        }

        public void Parse(List<PdfLineStructure> lines, PdfTaggingResult result, DocLanguage language)
        {
            new EnactmentParser(_registry).Parse(lines, result, language);

            if (result.Documents.Count == 0)
                result.Notes.Add($"No {language} amending enactment was found in this PDF.");
        }
    }
}
