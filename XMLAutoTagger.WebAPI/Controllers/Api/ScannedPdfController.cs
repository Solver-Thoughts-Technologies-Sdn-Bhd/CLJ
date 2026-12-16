using System;
using System.Collections.Concurrent;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using XMLAutoTagger.Application.Common.Interfaces;
using XMLAutoTagger.Application.Features.ScannedPdf.DTOs;

namespace XMLAutoTagger.WebAPI.Controllers.Api
{
    [ApiController]
    [Route("api/scanned-pdf")]
    public class ScannedPdfController : ControllerBase
    {
        private static readonly ConcurrentDictionary<string, ScannedPdfProgressDto> Jobs = new();
        private readonly IScannedPdfService _scannedPdfService;
        private readonly IPermissionService _permissionService;
        private readonly IServiceScopeFactory _scopeFactory;

        public ScannedPdfController(
            IScannedPdfService scannedPdfService,
            IPermissionService permissionService,
            IServiceScopeFactory scopeFactory)
        {
            _scannedPdfService = scannedPdfService;
            _permissionService = permissionService;
            _scopeFactory = scopeFactory;
        }

        [HttpPost("start")]
        [Consumes("multipart/form-data")]
        public async Task<IActionResult> Start(
            [FromForm] IFormFile file,
            [FromForm] string scanType = ScannedPdfTypes.Auto,
            [FromForm] string modelType = "instant",
            [FromForm] string language = "auto",
            [FromForm] bool dualColumn = false,
            [FromForm] string columnMode = "auto")
        {
            if (columnMode.Equals("dual", StringComparison.OrdinalIgnoreCase))
                dualColumn = true;
            if (!await _permissionService.CanCurrentUserEditScreenAsync("ocr_scanned"))
            {
                return StatusCode(StatusCodes.Status403Forbidden, new { success = false, message = "Access denied: You do not have edit permission for Scanned PDF OCR." });
            }
            if (file == null || file.Length == 0)
                return BadRequest(new { success = false, message = "Please upload a PDF file." });
            if (!file.FileName.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
                return BadRequest(new { success = false, message = "Only .pdf files are supported." });

            var pdfBytes = new MemoryStream();
            await file.CopyToAsync(pdfBytes);
            var rawBytes = pdfBytes.ToArray();
            var fileName = file.FileName;

            var jobId = Guid.NewGuid().ToString("N");
            Jobs[jobId] = new ScannedPdfProgressDto
            {
                JobId = jobId,
                Percent = 2,
                ActiveStep = 1,
                Title = "Processing Document...",
                Subtitle = "Queued for processing..."
            };

            _ = Task.Run(async () =>
            {
                try
                {
                    using var scope = _scopeFactory.CreateScope();
                    var svc = scope.ServiceProvider.GetRequiredService<IScannedPdfService>();
                    await using var ms = new MemoryStream(rawBytes);

                    var progress = new DirectProgress<ScannedPdfProgressDto>(snap =>
                    {
                        snap.JobId = jobId;
                        snap.Title = "Processing Document...";
                        Jobs[jobId] = snap;
                    });

                    var res = await svc.ProcessAsync(ms, fileName, scanType, modelType, language, dualColumn, CancellationToken.None, progress);
                    Jobs[jobId] = new ScannedPdfProgressDto
                    {
                        JobId = jobId,
                        Percent = 100,
                        ActiveStep = 4,
                        Title = res.Success ? "Extraction Complete!" : "Processing Failed",
                        Subtitle = res.Success ? "Rendering XML, images, and side-by-side preview..." : res.Message,
                        ParserChecks = res.ParserChecks,
                        Completed = true,
                        Failed = !res.Success,
                        ErrorMessage = res.Success ? null : res.Message,
                        Result = res
                    };
                }
                catch (Exception ex)
                {
                    Jobs[jobId] = new ScannedPdfProgressDto
                    {
                        JobId = jobId,
                        Percent = 100,
                        ActiveStep = 4,
                        Title = "Processing Failed",
                        Subtitle = ex.Message,
                        Completed = true,
                        Failed = true,
                        ErrorMessage = ex.Message
                    };
                }
            });

            return Ok(new { success = true, jobId });
        }

        [HttpGet("status/{jobId}")]
        public IActionResult Status(string jobId)
        {
            if (!Jobs.TryGetValue(jobId, out var snap))
                return NotFound(new { success = false, message = "Job not found." });
            return Ok(snap);
        }

        private sealed class DirectProgress<T> : IProgress<T>
        {
            private readonly Action<T> _handler;
            public DirectProgress(Action<T> handler) => _handler = handler;
            public void Report(T value) => _handler(value);
        }

        [HttpPost("process")]
        [Consumes("multipart/form-data")]
        [ProducesResponseType(typeof(ScannedPdfResultDto), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status403Forbidden)]
        public async Task<IActionResult> Process(
            [FromForm] IFormFile file,
            [FromForm] string scanType = ScannedPdfTypes.Auto,
            [FromForm] string modelType = "tesseract",
            [FromForm] string language = "auto",
            [FromForm] bool dualColumn = false,
            CancellationToken ct = default)
        {
            if (!await _permissionService.CanCurrentUserEditScreenAsync("ocr_scanned"))
            {
                return StatusCode(StatusCodes.Status403Forbidden, new ScannedPdfResultDto
                {
                    Success = false,
                    Message = "Access denied: You do not have edit permission for Scanned PDF OCR."
                });
            }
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
