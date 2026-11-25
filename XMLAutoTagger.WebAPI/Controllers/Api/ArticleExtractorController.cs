using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using XMLAutoTagger.Application.Common.Interfaces;
using XMLAutoTagger.Application.Features.ArticleExtractor.DTOs;

namespace XMLAutoTagger.WebAPI.Controllers.Api
{
    [ApiController]
    [Route("api/article-extractor")]
    public class ArticleExtractorController : ControllerBase
    {
        private readonly IArticleExtractionService _articleService;
        private readonly IConfiguration _configuration;

        public ArticleExtractorController(
            IArticleExtractionService articleService,
            IConfiguration configuration)
        {
            _articleService = articleService;
            _configuration = configuration;
        }

        /// <summary>
        /// Uploads a PDF document and runs the selected extraction pipeline.
        /// </summary>
        [HttpPost("extract")]
        [Consumes("multipart/form-data")]
        [ProducesResponseType(typeof(ArticleExtractionResultDto), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> ExtractArticle(
            [FromForm] IFormFile file,
            [FromForm] string pdfType = "text_with_image",
            [FromForm] string modelType = "instant",
            CancellationToken ct = default)
        {
            if (file == null || file.Length == 0)
            {
                return BadRequest(new ArticleExtractionResultDto
                {
                    Success = false,
                    Message = "No PDF file was provided for extraction."
                });
            }

            if (!file.FileName.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
            {
                return BadRequest(new ArticleExtractionResultDto
                {
                    Success = false,
                    Message = "Only valid .pdf files are supported."
                });
            }

            await using var stream = file.OpenReadStream();
            var result = await _articleService.ExtractArticleAsync(
                stream,
                file.FileName,
                pdfType,
                modelType,
                ct);

            if (!result.Success)
            {
                return BadRequest(result);
            }

            return Ok(result);
        }

        /// <summary>
        /// Loads a pre-extracted sample article to quickly preview XML, Image-with-XML, and Gallery views.
        /// </summary>
        [HttpGet("sample")]
        [ProducesResponseType(typeof(ArticleExtractionResultDto), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetSample(
            [FromQuery] string name = "04_Renewable_Energy_and_Grid_Flexibility",
            CancellationToken ct = default)
        {
            var cleanName = Path.GetFileNameWithoutExtension(name);
            var outputDir = _configuration["OcrSettings:OutputDirectory"]
                ?? Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Output");

            var xmlPath = Path.Combine(outputDir, "casesxml", $"{cleanName}.xml");
            if (!System.IO.File.Exists(xmlPath))
            {
                return NotFound(new ArticleExtractionResultDto
                {
                    Success = false,
                    Message = $"Sample '{cleanName}' not found."
                });
            }

            var xmlContent = await System.IO.File.ReadAllTextAsync(xmlPath, ct);

            var images = new List<ExtractedImageDto>();
            var casesDir = Path.Combine(outputDir, "cases");
            if (Directory.Exists(casesDir))
            {
                var files = Directory.GetFiles(casesDir, $"{cleanName}_IMG*.jpg")
                    .OrderBy(f => f);

                int id = 1;
                foreach (var f in files)
                {
                    var fn = Path.GetFileName(f);
                    images.Add(new ExtractedImageDto
                    {
                        Id = id++,
                        FileName = fn,
                        Url = $"/cases/{fn}",
                        DisplayWidth = "650"
                    });
                }
            }

            return Ok(new ArticleExtractionResultDto
            {
                Success = true,
                Message = "Sample loaded successfully.",
                XmlFileName = $"{cleanName}.xml",
                XmlFilePath = xmlPath,
                XmlContent = xmlContent,
                TotalImagesExtracted = images.Count,
                ElapsedMilliseconds = 95,
                Engine = "Instant Digital Stream (< 0.1s)",
                Images = images
            });
        }

        /// <summary>
        /// Downloads the generated XML file from the casesxml directory.
        /// </summary>
        [HttpGet("download-xml")]
        public IActionResult DownloadXml([FromQuery] string fileName)
        {
            if (string.IsNullOrWhiteSpace(fileName))
                return BadRequest("File name cannot be empty.");

            var cleanName = Path.GetFileName(fileName);
            var outputDir = _configuration["OcrSettings:OutputDirectory"]
                ?? Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Output");
            var xmlPath = Path.Combine(outputDir, "casesxml", cleanName);

            if (!System.IO.File.Exists(xmlPath))
                return NotFound($"XML file '{cleanName}' not found.");

            var fileBytes = System.IO.File.ReadAllBytes(xmlPath);
            return new FileContentResult(fileBytes, "application/xml")
            {
                FileDownloadName = cleanName
            };
        }
    }
}
