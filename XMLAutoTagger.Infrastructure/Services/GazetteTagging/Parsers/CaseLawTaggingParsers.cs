using System.Text.RegularExpressions;
using XMLAutoTagger.Infrastructure.Services.GazetteTagging.Services;

namespace XMLAutoTagger.Infrastructure.Services.GazetteTagging.Parsers
{
    public abstract class CaseLawParserBase : IDocumentParser
    {
        public abstract DocumentKind Kind { get; }
        public bool IsImplemented => true;

        public virtual ValidationResult Validate(List<PdfLineStructure> lines, DocLanguage language)
        {
            var result = new ValidationResult();
            if (lines.Count == 0)
            {
                result.Errors.Add("No text could be read from the PDF (is it a scanned image?).");
                return result;
            }

            string sample = string.Join(" ", lines.Take(60).Select(l => l.Text));
            bool looksLikeCase = Regex.IsMatch(
                sample,
                @"\b(COURT|MAHKAMAH|JUDGMENT|JUDGEMENT|PENGHAKIMAN|AWARD|PLAINTIFF|DEFENDANT|APPELLANT|RESPONDENT|PENDAKWA|PERAYU|RESPONDEN)\b",
                RegexOptions.IgnoreCase);

            if (!looksLikeCase)
                result.Warnings.Add($"No standard court/judgment header found for {Kind}; attempting {Kind} extraction anyway.");

            return result;
        }

        public void Parse(List<PdfLineStructure> lines, PdfTaggingResult result, DocLanguage language)
        {
            // Handled via ILegalPdfConversionService in PdfTaggingService.
        }
    }

    public sealed class CljuCaseParser : CaseLawParserBase
    {
        public override DocumentKind Kind => DocumentKind.CLJU;
    }

    public sealed class IlruCaseParser : CaseLawParserBase
    {
        public override DocumentKind Kind => DocumentKind.ILRU;
    }

    public sealed class SmcuCaseParser : CaseLawParserBase
    {
        public override DocumentKind Kind => DocumentKind.SMCU;
    }
}
