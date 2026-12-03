using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using XMLAutoTagger.Infrastructure.Services.Legislation.Models;
using XMLAutoTagger.Infrastructure.Services.Legislation.Services;
using XMLAutoTagger.Infrastructure.Services.Legislation.Xml;

namespace XMLAutoTagger.WebAPI.Controllers.Api
{
    [ApiController]
    [Route("api/legislation")]
    public class LegislationController : ControllerBase
    {
        private readonly ILegislationConversionService _svc;
        private readonly ConversionJobRunner _jobs;

        public LegislationController(ILegislationConversionService svc, ConversionJobRunner jobs)
        {
            _svc = svc;
            _jobs = jobs;
        }

        [HttpPost("start")]
        [Consumes("multipart/form-data")]
        [RequestSizeLimit(300_000_000)]
        public async Task<IActionResult> Start([FromForm] IFormFile pdf)
        {
            if (pdf == null || pdf.Length == 0) return BadRequest("Please choose a PDF file.");
            if (!pdf.FileName.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)) return BadRequest("Only .pdf files are supported.");

            using var ms = new MemoryStream();
            await pdf.CopyToAsync(ms);
            var job = _jobs.Start(ms.ToArray(), pdf.FileName);
            return Ok(new { jobId = job.Id });
        }

        [HttpGet("status/{id}")]
        public IActionResult Status(string id)
        {
            var j = _jobs.Get(id);
            if (j == null) return NotFound(new { error = "Job not found or expired." });

            var done = j.Status == JobStatus.Done;
            return Ok(new
            {
                status = j.Status.ToString(),
                percent = j.Percent,
                stage = j.Stage,
                error = j.Error,
                fileName = done ? j.FileName : null,
                xmlLength = done ? j.Xml?.Length : null,
                warnings = done ? j.Warnings : null,
                stats = done && j.Stats != null
                    ? new
                    {
                        sections = j.Stats.Sections,
                        notes = j.Stats.Notes,
                        schedules = j.Stats.Schedules,
                        pages = j.Stats.Pages
                    }
                    : null
            });
        }

        /// <summary>download=true: file; otherwise plain text (optionally truncated with max) for the on-page preview.</summary>
        [HttpGet("xml/{id}")]
        public IActionResult Xml(string id, [FromQuery] bool download = false, [FromQuery] int? max = null)
        {
            var j = _jobs.Get(id);
            if (j == null || j.Status != JobStatus.Done || j.Xml == null) return NotFound("Result not available.");
            if (download) return File(Encoding.UTF8.GetBytes(j.Xml), "application/xml", j.FileName);
            var text = max.HasValue && max.Value < j.Xml.Length ? j.Xml[..max.Value] : j.Xml;
            return Content(text, "text/plain; charset=utf-8");
        }

        [HttpPost("convert")]
        [Consumes("multipart/form-data")]
        [RequestSizeLimit(300_000_000)]
        public async Task<IActionResult> Convert([FromForm] IFormFile pdf, [FromForm] LegislationMetadata meta, CancellationToken ct)
        {
            if (pdf == null || pdf.Length == 0) return BadRequest("Please upload a PDF file.");
            await using var s = pdf.OpenReadStream();
            var r = await _svc.ConvertAsync(s, meta, ct);
            return File(Encoding.UTF8.GetBytes(LegislationXmlWriter.Serialize(r.Xml)), "application/xml", $"{meta.DocumentId}_0_V1.xml");
        }

        [HttpPost("report")]
        [Consumes("multipart/form-data")]
        [RequestSizeLimit(300_000_000)]
        public async Task<IActionResult> Report([FromForm] IFormFile pdf, [FromForm] LegislationMetadata meta, CancellationToken ct)
        {
            await using var s = pdf.OpenReadStream();
            var r = await _svc.ConvertAsync(s, meta, ct);
            return Ok(new { r.Stats, r.Warnings });
        }

        [HttpPost("compare")]
        [Consumes("multipart/form-data")]
        [RequestSizeLimit(300_000_000)]
        public async Task<IActionResult> Compare([FromForm] IFormFile pdf, [FromForm] IFormFile referenceXml, [FromForm] LegislationMetadata meta, CancellationToken ct)
        {
            await using var s = pdf.OpenReadStream();
            var r = await _svc.ConvertAsync(s, meta, ct);
            await using var rx = referenceXml.OpenReadStream();
            var reference = await XDocument.LoadAsync(rx, LoadOptions.None, ct);
            return Ok(new { r.Stats, Diff = StructuralDiff.Compare(r.Xml, reference), r.Warnings });
        }
    }
}
