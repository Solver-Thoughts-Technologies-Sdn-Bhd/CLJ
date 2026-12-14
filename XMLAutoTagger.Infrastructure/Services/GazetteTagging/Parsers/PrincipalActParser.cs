using System.Text.RegularExpressions;
using XMLAutoTagger.Infrastructure.Services.GazetteTagging.Services;

namespace XMLAutoTagger.Infrastructure.Services.GazetteTagging.Parsers
{
    /// <summary>
    /// Principal Act parser — delegates full Act extraction to <see cref="Legislation.Services.ILegislationConversionService"/>
    /// inside <see cref="PdfTaggingService"/>.
    /// </summary>
    public sealed class PrincipalActParser : IDocumentParser
    {
        public DocumentKind Kind => DocumentKind.PrincipalAct;

        public bool IsImplemented => true;

        public ValidationResult Validate(List<PdfLineStructure> lines, DocLanguage language)
        {
            var result = new ValidationResult();
            if (lines.Count == 0)
            {
                result.Errors.Add("No text could be read from the PDF (is it a scanned image?).");
                return result;
            }

            bool looksLikeAct = lines.Take(120).Any(l =>
                Regex.IsMatch(l.Text, @"\b(LAWS\s+OF\s+MALAYSIA|UNDANG-UNDANG\s+MALAYSIA|ACT\s+\d+|AKTA\s+\d+|ARRANGEMENT\s+OF\s+SECTIONS)\b", RegexOptions.IgnoreCase));

            if (!looksLikeAct)
            {
                result.Warnings.Add("No standard 'LAWS OF MALAYSIA' / 'Act N' cover header found; attempting Principal Act extraction anyway.");
            }

            return result;
        }

        public void Parse(List<PdfLineStructure> lines, PdfTaggingResult result, DocLanguage language)
        {
            // Handled via ILegislationConversionService in PdfTaggingService.
        }
    }
}
