using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using XMLAutoTagger.Application.Common.Interfaces;
using XMLAutoTagger.Application.Features.CaseLawRecords;
using XMLAutoTagger.Application.Features.CaseLawRecords.Commands;
using XMLAutoTagger.Application.Features.LegalPdf.DTOs;
using XMLAutoTagger.Application.Features.LegislationRecords;
using XMLAutoTagger.Application.Features.LegislationRecords.Commands;
using XMLAutoTagger.Application.Features.SubsidiaryRecords;
using XMLAutoTagger.Application.Features.SubsidiaryRecords.Commands;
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
        private readonly IMediator _mediator;
        private readonly ICurrentUserService _currentUser;

        public PdfTaggingController(
            IPdfTaggingService taggingService,
            DocumentParserFactory parsers,
            IMediator mediator,
            ICurrentUserService currentUser)
        {
            _taggingService = taggingService;
            _parsers = parsers;
            _mediator = mediator;
            _currentUser = currentUser;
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
            [FromForm] string? language = "en",
            [FromForm] bool saveToDb = true,
            [FromForm] string? versionLabel = null,
            [FromForm] Guid? actSubjectsId = null)
        {
            var error = ValidateRequest(pdfFile, category, kind);
            if (error != null)
            {
                return BadRequest(new { success = false, error });
            }

            try
            {
                byte[] pdfBytes;
                using (var ms = new MemoryStream())
                {
                    await pdfFile!.CopyToAsync(ms);
                    pdfBytes = ms.ToArray();
                }

                var result = await ConvertBytesAsync(pdfBytes, kind!.Value, only, language);

                SavePrincipalActResult? savedRecord = null;
                var savedSubsidiaryRecords = new List<SaveSubsidiaryResult>();
                var savedCaseLawRecords = new List<SaveCaseLawResult>();

                if (saveToDb && (kind.Value == DocumentKind.PrincipalAct || kind.Value == DocumentKind.AmendingAct) && result.Documents.Count > 0)
                {
                    try
                    {
                        var langName = string.Equals(language, "ms", StringComparison.OrdinalIgnoreCase) ? "MALAY" : "ENGLISH";
                        savedRecord = await _mediator.Send(new SavePrincipalActFromXmlCommand(new SavePrincipalActFromXmlRequest
                        {
                            XmlContent = result.Documents[0].Xml,
                            OriginalFileName = pdfFile.FileName,
                            PdfBytes = pdfBytes,
                            Language = langName,
                            VersionLabel = versionLabel,
                            ActSubjectsId = actSubjectsId,
                            UserId = _currentUser.UserId ?? Guid.Empty,
                            IsScanned = false,
                            IsAmending = kind.Value == DocumentKind.AmendingAct
                        }));
                    }
                    catch (Exception dbEx)
                    {
                        result.ValidationWarnings.Add("XML generated, but saving to Legislation DB failed: " + dbEx.Message);
                    }
                }
                else if (saveToDb && (kind.Value == DocumentKind.PuA || kind.Value == DocumentKind.PuB) && result.Documents.Count > 0)
                {
                    try
                    {
                        var langName = string.Equals(language, "ms", StringComparison.OrdinalIgnoreCase) ? "MALAY" : "ENGLISH";
                        var puKind = kind.Value == DocumentKind.PuB ? "PUB" : "PUA";
                        foreach (var doc in result.Documents)
                        {
                            var savedSub = await _mediator.Send(new SaveSubsidiaryFromXmlCommand(new SaveSubsidiaryFromXmlRequest
                            {
                                XmlContent = doc.Xml,
                                PuKind = puKind,
                                OriginalFileName = pdfFile.FileName,
                                PdfBytes = pdfBytes,
                                Language = langName,
                                VersionLabel = versionLabel,
                                ActSubjectsId = actSubjectsId,
                                UserId = _currentUser.UserId ?? Guid.Empty,
                                IsScanned = false
                            }));
                            savedSubsidiaryRecords.Add(savedSub);
                        }
                    }
                    catch (Exception dbEx)
                    {
                        result.ValidationWarnings.Add("XML generated, but saving to Subsidiary DB failed: " + dbEx.Message);
                    }
                }

                else if (saveToDb && (kind.Value is DocumentKind.CLJU or DocumentKind.ILRU or DocumentKind.SMCU) && result.Documents.Count > 0)
                {
                    try
                    {
                        var langName = string.Equals(language, "ms", StringComparison.OrdinalIgnoreCase) ? "BAHASAMALAYSIA" : "ENGLISH";
                        var pubType = kind.Value.ToString();
                        foreach (var doc in result.Documents)
                        {
                            var xdoc = System.Xml.Linq.XDocument.Parse(doc.Xml);
                            string El(string name) => xdoc.Descendants(name).FirstOrDefault()?.Value?.Trim() ?? string.Empty;
                            var savedCase = await _mediator.Send(new SaveCaseLawFromConversionCommand(new SaveCaseLawFromConversionRequest
                            {
                                PublicationType = pubType,
                                OriginalFileName = pdfFile.FileName,
                                PdfBytes = pdfBytes,
                                XmlContent = doc.Xml,
                                Metadata = new LegalMetadataDto
                                {
                                    DocumentId = Path.GetFileNameWithoutExtension(doc.FileName),
                                    CaseNumber = string.IsNullOrWhiteSpace(El("CASENUMBER")) ? doc.Number : El("CASENUMBER"),
                                    CaseNumberDisplay = El("CASENUMBER"),
                                    Title = string.IsNullOrWhiteSpace(El("TITLE")) ? doc.Title : El("TITLE"),
                                    Court = El("COURT"),
                                    Country = string.IsNullOrWhiteSpace(El("COUNTRY")) ? "MALAYSIA" : El("COUNTRY"),
                                    Judge = El("JUDGE"),
                                    JudgmentDate = El("DATE"),
                                    Counsel = El("COUNSEL"),
                                    Language = langName
                                },
                                UserId = _currentUser.UserId ?? Guid.Empty
                            }));
                            savedCaseLawRecords.Add(savedCase);
                        }
                    }
                    catch (Exception dbEx)
                    {
                        result.ValidationWarnings.Add("XML generated, but saving to Case Law DB failed: " + dbEx.Message);
                    }
                }

                return Ok(new
                {
                    success = true,
                    fileName = pdfFile!.FileName,
                    documents = result.Documents,
                    notes = result.Notes,
                    validationErrors = result.ValidationErrors,
                    validationWarnings = result.ValidationWarnings,
                    lines = showLines ? result.ExtractedLines : new List<string>(),
                    savedRecord,
                    savedSubsidiaryRecords,
                    savedCaseLawRecords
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
            return await ConvertBytesAsync(memory.ToArray(), kind, only, language);
        }

        private Task<PdfTaggingResult> ConvertBytesAsync(byte[] pdfBytes, DocumentKind kind, string? only, string? language)
        {
            using var memory = new MemoryStream(pdfBytes);
            var lang = string.Equals(language, "ms", StringComparison.OrdinalIgnoreCase)
                ? DocLanguage.Malay
                : string.Equals(language, "auto", StringComparison.OrdinalIgnoreCase)
                    ? DocLanguage.Auto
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
                return Task.FromResult(filtered);
            }

            return Task.FromResult(result);
        }
    }
}
