using System.Xml.Linq;
using XMLAutoTagger.Application.Common.Interfaces;
using XMLAutoTagger.Application.Features.LegalPdf.DTOs;
using XMLAutoTagger.Infrastructure.Services.GazetteTagging.Parsers;
using XMLAutoTagger.Infrastructure.Services.Legislation.Models;
using XMLAutoTagger.Infrastructure.Services.Legislation.Services;

namespace XMLAutoTagger.Infrastructure.Services.GazetteTagging.Services
{
    /// <summary>
    /// Reads the PDF once and hands the lines to the parser of the kind the user selected:
    /// first the parser's validation rules, then - only if they pass - its extraction rules.
    /// PrincipalAct delegates to <see cref="ILegislationConversionService"/>.
    /// </summary>
    public class PdfTaggingService : IPdfTaggingService
    {
        private readonly DocumentParserFactory _parsers;
        private readonly ITextRepairService _repair;
        private readonly ILegislationConversionService _legislationService;
        private readonly ILegalPdfConversionService _legalPdfService;

        public PdfTaggingService(
            DocumentParserFactory parsers,
            ITextRepairService repair,
            ILegislationConversionService legislationService,
            ILegalPdfConversionService legalPdfService)
        {
            _parsers = parsers;
            _repair = repair;
            _legislationService = legislationService;
            _legalPdfService = legalPdfService;
        }

        public PdfTaggingResult GenerateTaggedXml(Stream pdfStream, DocumentKind kind, DocLanguage language = DocLanguage.English)
        {
            var result = new PdfTaggingResult { Kind = kind };
            string label = DocumentCatalog.Get(kind).Label;

            IDocumentParser parser;
            try
            {
                parser = _parsers.Get(kind);
            }
            catch (NotSupportedException ex)
            {
                result.ValidationErrors.Add(ex.Message);
                return result;
            }

            // placeholder parsers: stop before reading the PDF
            if (!parser.IsImplemented)
            {
                result.ValidationErrors.Add($"The parser for '{label}' has not been created yet.");
                return result;
            }

            using var ms = new MemoryStream();
            pdfStream.CopyTo(ms);
            ms.Position = 0;

            var lines = PdfLineReader.ExtractLines(ms, _repair);
            _repair.FlushSuspectLog();

            result.ExtractedLines.AddRange(lines.Select(l => $"p{l.PageNumber} | {l.Text}" + (l.InMargin ? "   [margin]" : "")));

            if (lines.Count == 0)
            {
                result.ValidationErrors.Add("No text could be read from the PDF (is it a scanned image?).");
                return result;
            }

            // 1. validation rules of the selected type
            var validation = parser.Validate(lines, language);
            result.ValidationErrors.AddRange(validation.Errors);
            result.ValidationWarnings.AddRange(validation.Warnings);
            if (!validation.IsValid) return result;

            // 2. extraction rules of the selected type
            if (kind == DocumentKind.PrincipalAct)
            {
                try
                {
                    ms.Position = 0;
                    var meta = new LegislationMetadata
                    {
                        Language = language == DocLanguage.Malay ? "MALAY" : "ENGLISH"
                    };
                    var conv = _legislationService.ConvertAsync(ms, meta).GetAwaiter().GetResult();
                    result.ValidationWarnings.AddRange(conv.Warnings);

                    var xmlText = conv.Xml.Declaration != null
                        ? $"{conv.Xml.Declaration}\n{conv.Xml.ToString(SaveOptions.None)}"
                        : conv.Xml.ToString(SaveOptions.None);
                    var docTitle = conv.Xml.Root?.Element("LEGISLATION")?.Element("TITLE")?.Value ?? meta.DocumentId;

                    result.Documents.Add(new TaggedDocument
                    {
                        FileName = $"{meta.DocumentId}.xml",
                        Number = $"ACT {meta.Number}",
                        Title = docTitle,
                        Xml = xmlText
                    });
                }
                catch (Exception ex)
                {
                    result.ValidationErrors.Add($"Principal Act conversion failed: {ex.Message}");
                }
            }
            else if (kind is DocumentKind.CLJU or DocumentKind.ILRU or DocumentKind.SMCU)
            {
                try
                {
                    var pubCode = kind.ToString(); // CLJU | ILRU | SMCU
                    var docId = $"{pubCode}_{DateTime.UtcNow:yyyy}_{DateTime.UtcNow:MMddHHmmss}";
                    var langCode = language switch
                    {
                        DocLanguage.Malay => LegalDocumentLanguages.BahasaMalaysia,
                        DocLanguage.Auto => LegalDocumentLanguages.Auto,
                        _ => LegalDocumentLanguages.English
                    };
                    var conv = _legalPdfService.Convert(ms.ToArray(), docId, langCode);

                    if (conv.Response.Metadata?.Warnings != null)
                        result.ValidationWarnings.AddRange(conv.Response.Metadata.Warnings);

                    result.Documents.Add(new TaggedDocument
                    {
                        FileName = $"{docId}.xml",
                        Number = string.IsNullOrWhiteSpace(conv.Response.Metadata?.CaseNumber) ? docId : conv.Response.Metadata!.CaseNumber,
                        Title = string.IsNullOrWhiteSpace(conv.Response.Metadata?.Title) ? docId : conv.Response.Metadata!.Title,
                        Xml = conv.Response.Xml
                    });
                }
                catch (Exception ex)
                {
                    result.ValidationErrors.Add($"{label} conversion failed: {ex.Message}");
                }
            }
            else
            {
                parser.Parse(lines, result, language);
            }

            if (result.Documents.Count == 0 && result.ValidationErrors.Count == 0)
                result.Notes.Add($"No {language} {label} document was found in this PDF.");

            return result;
        }
    }
}
