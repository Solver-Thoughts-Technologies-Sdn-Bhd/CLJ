using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using XMLAutoTagger.Application.Common.Interfaces;
using XMLAutoTagger.Application.Features.ScannedPdf.DTOs;

namespace XMLAutoTagger.WebAPI.Controllers.Api
{
    [ApiController]
    [Route("api/scanned-pdf")]
    public class ScannedPdfController : ControllerBase
    {
        private readonly IScannedPdfService _scannedPdfService;

        public ScannedPdfController(IScannedPdfService scannedPdfService)
        {
            _scannedPdfService = scannedPdfService;
        }

        [HttpPost("process")]
        [Consumes("multipart/form-data")]
        [ProducesResponseType(typeof(ScannedPdfResultDto), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> Process(
            [FromForm] IFormFile file,
            [FromForm] string scanType = ScannedPdfTypes.Auto,
            [FromForm] string modelType = "tesseract",
            [FromForm] string language = "auto",
            [FromForm] bool dualColumn = false,
            CancellationToken ct = default)
        {
            if (file == null || file.Length == 0)
            {
                return BadRequest(new ScannedPdfResultDto
                {
                    Success = false,
                    Message = "Please upload a PDF file."
                });
            }

            if (!file.FileName.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
            {
                return BadRequest(new ScannedPdfResultDto
                {
                    Success = false,
                    Message = "Only .pdf files are supported."
                });
            }

            await using var stream = file.OpenReadStream();
            var result = await _scannedPdfService.ProcessAsync(stream, file.FileName, scanType, modelType, language, dualColumn, ct);
            if (!result.Success)
            {
                return BadRequest(result);
            }

            return Ok(result);
        }
    }
}
