using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using XMLAutoTagger.Application.Common.Interfaces;
using XMLAutoTagger.Application.Features.CaseLawRecords;
using XMLAutoTagger.Application.Features.CaseLawRecords.Commands;
using XMLAutoTagger.Application.Features.LegalPdf.DTOs;
using XMLAutoTagger.Infrastructure.Services.LegalPdf.Models;

namespace XMLAutoTagger.WebAPI.Controllers.Api
{
    [ApiController]
    [Route("api/legal-pdf")]
    public class LegalPdfController : ControllerBase
    {
        private readonly ILegalPdfConversionService _conversionService;
        private readonly ITimeLimitedDataProtector _reviewProtector;
        private readonly IMediator _mediator;
        private readonly ICurrentUserService _currentUser;
        private readonly ILogger<LegalPdfController> _logger;

        public LegalPdfController(
            ILegalPdfConversionService conversionService,
            IDataProtectionProvider protectionProvider,
            IMediator mediator,
            ICurrentUserService currentUser,
            ILogger<LegalPdfController> logger)
        {
            _conversionService = conversionService;
            _reviewProtector = protectionProvider
                .CreateProtector("Casefile.ClassificationReview.v1")
                .ToTimeLimitedDataProtector();
            _mediator = mediator;
            _currentUser = currentUser;
            _logger = logger;
        }

        /// <summary>
        /// Lists all supported courts for classification selection.
        /// </summary>
        [HttpGet("courts")]
        [ProducesResponseType(typeof(IReadOnlyList<CourtOptionDto>), StatusCodes.Status200OK)]
        public IActionResult GetCourts()
        {
            return Ok(_conversionService.GetSupportedCourts());
        }

        /// <summary>
        /// Uploads a legal judgment PDF and converts it to bilingual Court/Table XML.
        /// </summary>
        [HttpPost("convert")]
        [Consumes("multipart/form-data")]
        [RequestSizeLimit(21 * 1024 * 1024)]
        [ProducesResponseType(typeof(LegalConversionResponseDto), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(LegalConversionResponseDto), StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> ConvertPdf(
            [FromForm] IFormFile file,
            [FromForm] string? documentId = null,
            [FromForm] string language = LegalDocumentLanguages.Auto,
            CancellationToken ct = default)
        {
            if (file == null || file.Length == 0 || file.Length > 20 * 1024 * 1024)
            {
                return BadRequest(new LegalConversionResponseDto
                {
                    Success = false,
                    Message = "Upload a non-empty PDF no larger than 20 MB."
                });
            }

            if (!string.Equals(Path.GetExtension(file.FileName), ".pdf", StringComparison.OrdinalIgnoreCase))
            {
                return BadRequest(new LegalConversionResponseDto
                {
                    Success = false,
                    Message = "Only .pdf files are accepted."
                });
            }

            if (language != LegalDocumentLanguages.Auto && !LegalDocumentLanguages.IsSupported(language))
            {
                return BadRequest(new LegalConversionResponseDto
                {
                    Success = false,
                    Message = "Unsupported language. Choose AUTO, ENGLISH, or MALAYSIAN."
                });
            }

            using var ms = new MemoryStream();
            await file.CopyToAsync(ms, ct);
            var bytes = ms.ToArray();

            if (bytes.Length < 5 || Encoding.ASCII.GetString(bytes, 0, 5) != "%PDF-")
            {
                return BadRequest(new LegalConversionResponseDto
                {
                    Success = false,
                    Message = "The file does not have a valid PDF signature."
                });
            }

            var baseName = Path.GetFileNameWithoutExtension(file.FileName);
            var match = Regex.Match(baseName, @"(?:CLJU|ILRU|SMCU)_\d{4}_\d+", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(2));
            var resolvedId = !string.IsNullOrWhiteSpace(documentId)
                ? documentId.Trim()
                : (match.Success ? match.Value.ToUpperInvariant() : "CASE_" + Guid.NewGuid().ToString("N"));

            try
            {
                var resultWithState = _conversionService.Convert(bytes, resolvedId, language, ct);
                resultWithState.Response.ReviewToken = _reviewProtector.Protect(
                    resultWithState.SerializedState,
                    TimeSpan.FromMinutes(30));

                try
                {
                    var saved = await _mediator.Send(new SaveCaseLawFromConversionCommand(new SaveCaseLawFromConversionRequest
                    {
                        OriginalFileName = file.FileName,
                        PdfBytes = bytes,
                        XmlContent = resultWithState.Response.Xml,
                        TablesXml = resultWithState.Response.TablesXml,
                        PageTablesXml = resultWithState.Response.PageTablesXml,
                        PageCount = resultWithState.Response.PageCount,
                        Metadata = resultWithState.Response.Metadata,
                        UserId = _currentUser.UserId ?? Guid.Empty,
                        IsScanned = false
                    }), ct);
                    resultWithState.Response.SavedJudgmentId = saved.CaseJudgmentId;
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Case law persistence to caselaw.* failed for {FileName}; returning XML anyway.", file.FileName);
                }

                return Ok(resultWithState.Response);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (ConversionException ex)
            {
                return BadRequest(new LegalConversionResponseDto
                {
                    Success = false,
                    Message = ex.Message
                });
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Legal PDF conversion failed");
                return BadRequest(new LegalConversionResponseDto
                {
                    Success = false,
                    Message = "Unable to read this PDF. It may be encrypted, damaged, or unsupported."
                });
            }
        }

        /// <summary>
        /// Confirms court, trial type, and publication type to regenerate final XML.
        /// </summary>
        [HttpPost("confirm")]
        [ProducesResponseType(typeof(LegalConversionResponseDto), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(LegalConversionResponseDto), StatusCodes.Status400BadRequest)]
        public IActionResult ConfirmClassification([FromBody] ConfirmLegalClassificationRequest request)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(new LegalConversionResponseDto
                {
                    Success = false,
                    Message = "Select a valid court, trial type (CIVIL/CRIMINAL), and publication type (REPORT/UNREPORTED)."
                });
            }

            string unprotectedState;
            try
            {
                unprotectedState = _reviewProtector.Unprotect(request.ReviewToken);
            }
            catch (Exception ex) when (ex is CryptographicException or FormatException or ArgumentException)
            {
                return BadRequest(new LegalConversionResponseDto
                {
                    Success = false,
                    Message = "Review session expired or could not be verified. Please upload the PDF again."
                });
            }

            try
            {
                var updated = _conversionService.ConfirmClassification(
                    unprotectedState,
                    request.CourtId,
                    request.TrialType,
                    request.PublicationType);

                updated.Response.ReviewToken = _reviewProtector.Protect(
                    updated.SerializedState,
                    TimeSpan.FromMinutes(30));

                return Ok(updated.Response);
            }
            catch (ConversionException ex)
            {
                return BadRequest(new LegalConversionResponseDto
                {
                    Success = false,
                    Message = ex.Message
                });
            }
        }
    }
}
