using System.ComponentModel.DataAnnotations;
using CemsHub.Application;
using CemsHub.Domain;
using CemsHub.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace CemsHub.Web.Controllers.Api;

[ApiController]
[Route("api/v1/cems/imports")]
public class CemsImportsController(
    ICemsData data,
    ISubscriberService service,
    ICemsCurrentUser user,
    FileVault vault,
    IConfiguration config,
    ILogger<CemsImportsController> log) : ControllerBase
{
    private static readonly SemaphoreSlim Gate = new(1, 1);

    [HttpGet("status")]
    public async Task<IActionResult> Status() => Ok(new { hasImported = await data.HasImportedAsync() });

    [HttpGet("{id:guid}/file")]
    public async Task<IActionResult> Download(Guid id)
    {
        var job = await data.GetImportJobAsync(id);
        return job is null ? NotFound() : File(await vault.ReadAsync(job.StoredPath), Xlsx.Mime, job.FileName);
    }

    [HttpPost]
    [RequestSizeLimit(52_428_800)]
    public async Task<IActionResult> Upload(IFormFile file, CancellationToken ct)
    {
        if (file is null || file.Length == 0) return BadRequest(new { errors = new[] { "Choose an .xlsx file." } });
        if (file.Length > Xlsx.MaxBytes) return BadRequest(new { errors = new[] { "The file is larger than 50 MB." } });

        await using var ms = new MemoryStream();
        await file.CopyToAsync(ms, ct);
        var bytes = ms.ToArray();
        var name = Xlsx.CleanName(file.FileName);

        if (Xlsx.Inspect(bytes, name, file.ContentType) is { } reason)
            return BadRequest(new { errors = new[] { reason } });

        if (config.GetValue("Features:CemsHub:Clam:Enabled", false))
        {
            try
            {
                var host = config["Features:CemsHub:Clam:Host"] ?? "localhost";
                var port = config.GetValue("Features:CemsHub:Clam:Port", 3310);
                if (!await ClamAv.IsCleanAsync(bytes, host, port, ct))
                    return BadRequest(new { errors = new[] { "The malware scanner rejected this file." } });
            }
            catch (Exception ex) when (ex is IOException or System.Net.Sockets.SocketException)
            {
                log.LogError(ex, "ClamAV scanner unavailable");
                return StatusCode(503, new { errors = new[] { "The malware scanner is unavailable. Nothing was imported." } });
            }
        }

        await Gate.WaitAsync(ct);
        try
        {
            if (await data.HasImportedAsync())
                return Conflict(new { errors = new[] { "The one-time import has already been completed." } });

            List<Dictionary<string, string>> rows;
            try { rows = Xlsx.Read(bytes); }
            catch (Exception ex) when (ex is InvalidDataException or System.Xml.XmlException or FormatException or ArgumentException or NullReferenceException)
            {
                return BadRequest(new { errors = new[] { "The worksheet could not be read." } });
            }

            var jobId = Guid.NewGuid();
            var path = await vault.SaveAsync(user.Name, jobId, bytes);
            int imported = 0;
            var errors = new List<string>();

            foreach (var (row, idx) in rows.Select((r, i) => (r, i + 2)))
            {
                string Cell(string key) => row.GetValueOrDefault(key, "");
                var input = new SubscriberInput
                {
                    FullName = Cell("full name"),
                    Email = Cell("email"),
                    Organisation = Cell("organisation"),
                    Phone = Cell("phone"),
                    Status = UserStatus.Active,
                    Selected = Enum.GetValues<SubscriptionItem>()
                        .Where(i => Cell(i.Text().ToLowerInvariant()).Equals("Y", StringComparison.OrdinalIgnoreCase))
                        .ToList()
                };
                var invalid = new List<ValidationResult>();
                var ok = Validator.TryValidateObject(input, new ValidationContext(input), invalid, true);
                var problems = ok
                    ? (await service.SaveAsync(input)).Values.ToList()
                    : invalid.Select(v => v.ErrorMessage!).ToList();

                if (problems.Count == 0) imported++;
                else errors.Add($"Row {idx}: {string.Join(" ", problems)}");
            }

            var job = new ImportJob
            {
                Id = jobId,
                Owner = user.Name,
                FileName = name,
                StoredPath = path,
                Imported = imported,
                Rejected = errors.Count,
                Errors = string.Join('\n', errors.Take(200)),
                CreatedUtc = DateTime.UtcNow
            };
            await data.AddImportJobAsync(job);
            return Ok(job);
        }
        finally { Gate.Release(); }
    }
}
