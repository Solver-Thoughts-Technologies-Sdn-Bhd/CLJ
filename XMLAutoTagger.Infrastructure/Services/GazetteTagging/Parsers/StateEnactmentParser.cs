using System.Text.RegularExpressions;
using XMLAutoTagger.Infrastructure.Services.GazetteTagging.Services;

namespace XMLAutoTagger.Infrastructure.Services.GazetteTagging.Parsers
{
    /// <summary>
    /// Principal State Enactment parser (e.g., Enactment 21 / Enakmen 21 -> MY_AE_SOA_2026_021).
    /// Delegates parsing to <see cref="EnactmentParser"/>.
    /// </summary>
    public sealed class StateEnactmentParser : IDocumentParser
    {
        private readonly PrincipalActRegistry _registry;

        public StateEnactmentParser(PrincipalActRegistry registry)
        {
            _registry = registry;
        }

        public DocumentKind Kind => DocumentKind.StateEnactment;

        public bool IsImplemented => true;

        public ValidationResult Validate(List<PdfLineStructure> lines, DocLanguage language)
        {
            var result = new ValidationResult();
            var body = lines.Where(l => !l.InMargin).ToList();

            if (!body.Any(l => EnactmentParser.IsKeyLine(l.Text)))
            {
                result.Errors.Add("No State Enactment header (\"Enactment 21\" / \"Enakmen 21\") was found.");
                return result;
            }

            bool hasEnglish = body.Any(l => Regex.IsMatch(l.Text, @"^Enactment\s+A?\d{1,3}$", RegexOptions.IgnoreCase));
            bool hasMalay = body.Any(l => Regex.IsMatch(l.Text, @"^Enakmen\s+A?\d{1,3}$", RegexOptions.IgnoreCase));

            if (language == DocLanguage.English && !hasEnglish)
                result.Errors.Add("English was selected but only the Malay version (\"Enakmen N\") was found. Select Malay.");
            if (language == DocLanguage.Malay && !hasMalay)
                result.Errors.Add("Malay was selected but only the English version (\"Enactment N\") was found. Select English.");

            return result;
        }

        public void Parse(List<PdfLineStructure> lines, PdfTaggingResult result, DocLanguage language)
        {
            new EnactmentParser(_registry).Parse(lines, result, language);

            if (result.Documents.Count == 0)
                result.Notes.Add($"No {language} state enactment was found in this PDF.");
        }
    }
}
