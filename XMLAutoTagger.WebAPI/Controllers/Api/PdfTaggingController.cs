using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using XMLAutoTagger.Infrastructure.Services.GazetteTagging.Parsers;
using XMLAutoTagger.Infrastructure.Services.GazetteTagging.Services;

namespace XMLAutoTagger.WebAPI.Controllers.Api
{
    [ApiController]
    [Route("api/pdf-tagging")]
    public class PdfTaggingController : ControllerBase
    {
        private const long MaxFileSize = 50L * 1024 * 1024; // 50 MB

        private readonly IPdfTaggingService _taggingService;
        private readonly DocumentParserFactory _parsers;

        public PdfTaggingController(IPdfTaggingService taggingService, DocumentParserFactory parsers)
        {
            _taggingService = taggingService;
            _parsers = parsers;
        }

        public sealed record KindOptionDto(string Value, string Category, string Label, string Rules, bool Implemented);

        [HttpGet("kinds")]
        public IActionResult GetKinds()
        {
            var kinds = DocumentCatalog.All
                .Select(k => new KindOptionDto(k.Kind.ToString(), k.Category.ToString(), k.Label, k.Rules, _parsers.IsImplemented(k.Kind)))
                .ToList();
            return Ok(kinds);
        }

        [HttpPost("preview")]
        [Consumes("multipart/form-data")]
        [RequestSizeLimit(MaxFileSize)]
        public async Task<IActionResult> Preview(
            [FromForm] IFormFile? pdfFile,
            [FromForm] DocumentCategory? category,
            [FromForm] DocumentKind? kind,
            [FromForm] string? only = null,
            [FromForm] bool showLines = false,
            [FromForm] string? language = "en")
        {
            var error = ValidateRequest(pdfFile, category, kind);
            if (error != null)
            {
                return BadRequest(new { success = false, error });
            }

            try
            {
                var result = await ConvertAsync(pdfFile!, kind!.Value, only, language);
                return Ok(new
                {
                    success = true,
                    fileName = pdfFile!.FileName,
                    documents = result.Documents,
                    notes = result.Notes,
                    validationErrors = result.ValidationErrors,
                    validationWarnings = result.ValidationWarnings,
                    lines = showLines ? result.ExtractedLines : new List<string>()
                });
            }
            catch (Exception ex)
            {
                return BadRequest(new { success = false, error = "Could not read the PDF: " + ex.Message });
            }
        }

        [HttpPost("download")]
        [Consumes("multipart/form-data")]
        [RequestSizeLimit(MaxFileSize)]
        public async Task<IActionResult> Download(
            [FromForm] IFormFile? pdfFile,
            [FromForm] DocumentCategory? category,
            [FromForm] DocumentKind? kind,
            [FromForm] string? only = null,
            [FromForm] string? language = "en")
        {
            var error = ValidateRequest(pdfFile, category, kind);
            if (error != null)
            {
                return BadRequest(new { success = false, error });
            }

            try
            {
                var result = await ConvertAsync(pdfFile!, kind!.Value, only, language);
                if (result.Documents.Count == 0)
                {
                    return BadRequest(new
                    {
                        success = false,
                        error = (result.ValidationErrors.Count == 0 && result.Notes.Count == 0) ? "No XML was generated." : null,
                        validationErrors = result.ValidationErrors,
                        validationWarnings = result.ValidationWarnings,
                        notes = result.Notes
                    });
                }

                if (result.Documents.Count == 1)
                {
                    var doc = result.Documents[0];
                    return File(Encoding.UTF8.GetBytes(doc.Xml), "application/xml", doc.FileName);
                }

                using var memory = new MemoryStream();
                using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, true))
                {
                    foreach (var doc in result.Documents)
                    {
                        var entry = zip.CreateEntry(doc.FileName);
                        using var entryStream = entry.Open();
                        var bytes = Encoding.UTF8.GetBytes(doc.Xml);
                        entryStream.Write(bytes, 0, bytes.Length);
                    }
                }

                var zipName = Path.GetFileNameWithoutExtension(pdfFile!.FileName) + ".zip";
                return File(memory.ToArray(), "application/zip", zipName);
            }
            catch (Exception ex)
            {
                return BadRequest(new { success = false, error = "Could not read the PDF: " + ex.Message });
            }
        }

        private string? ValidateRequest(IFormFile? file, DocumentCategory? category, DocumentKind? kind)
        {
            if (category == null) return "Please choose the file category (Acts or Case Law).";
            if (kind == null) return "Please choose the type of the file you are uploading.";

            var info = DocumentCatalog.Get(kind.Value);
            if (info.Category != category)
                return $"'{info.Label}' is not a type of {DocumentCatalog.CategoryLabel(category.Value)}. Please choose the type again.";

            if (!_parsers.IsImplemented(kind.Value))
                return $"The parser for '{info.Label}' has not been created yet.";

            if (file == null || file.Length == 0)
                return "Please choose a PDF file to upload.";

            if (file.Length > MaxFileSize)
                return "The file is too large (maximum 50 MB).";

            if (!Path.GetExtension(file.FileName).Equals(".pdf", StringComparison.OrdinalIgnoreCase))
                return "Only .pdf files are allowed.";

            return null;
        }

        private async Task<PdfTaggingResult> ConvertAsync(IFormFile file, DocumentKind kind, string? only, string? language)
        {
            using var memory = new MemoryStream();
            await file.CopyToAsync(memory);
            memory.Position = 0;

            var lang = string.Equals(language, "ms", StringComparison.OrdinalIgnoreCase)
                ? DocLanguage.Malay
                : DocLanguage.English;
            var result = _taggingService.GenerateTaggedXml(memory, kind, lang);

            if (!string.IsNullOrWhiteSpace(only))
            {
                var filtered = new PdfTaggingResult { Kind = result.Kind };
                filtered.Documents.AddRange(result.Documents.Where(d =>
                    d.Number.Contains(only.Trim(), StringComparison.OrdinalIgnoreCase)));
                filtered.Notes.AddRange(result.Notes);
                filtered.ValidationErrors.AddRange(result.ValidationErrors);
                filtered.ValidationWarnings.AddRange(result.ValidationWarnings);
                filtered.ExtractedLines.AddRange(result.ExtractedLines);
                return filtered;
            }

            return result;
        }
    }
}
