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

    [HttpGet("sample")]
    public IActionResult DownloadSample()
    {
        var bytes = BuildSampleXlsx();
        return File(bytes, Xlsx.Mime, "cems_import_sample.xlsx");
    }

    private static byte[] BuildSampleXlsx()
    {
        static string Esc(string s) => s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");

        string[] cols = ["A", "B", "C", "D", "E", "F", "G", "H"];
        string[][] rows =
        [
            ["Full name", "Email", "Organisation", "Phone", "Prime", "Pulse", "Office users", "Subscribers"],
            ["Sample Subscriber One", "sample.one@cljdemo.my", "CLJ Legal Sdn Bhd", "012-345 6789", "Y", "Y", "", ""],
            ["Sample Subscriber Two", "sample.two@cljdemo.my", "Demo Chambers", "013-456 7890", "", "Y", "", "Y"],
            ["Sample Office User", "office.demo@cljdemo.my", "CLJ Head Office", "03-2161 2345", "", "", "Y", ""]
        ];

        // Build shared strings table (t="s") for universal Excel / ONLYOFFICE / LibreOffice compatibility
        var sharedStrings = new List<string>();
        var ssIndex = new Dictionary<string, int>(StringComparer.Ordinal);
        int GetSs(string val)
        {
            if (ssIndex.TryGetValue(val, out var idx)) return idx;
            idx = sharedStrings.Count;
            sharedStrings.Add(val);
            ssIndex[val] = idx;
            return idx;
        }

        var sheetSb = new System.Text.StringBuilder();
        sheetSb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
        sheetSb.Append("<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">");
        sheetSb.Append($"<dimension ref=\"A1:H{rows.Length}\"/>");
        sheetSb.Append("<sheetViews><sheetView tabSelected=\"1\" workbookViewId=\"0\"/></sheetViews>");
        sheetSb.Append("<sheetFormatPr defaultRowHeight=\"15\"/>");
        sheetSb.Append("<cols>");
        int[] widths = [24, 28, 22, 16, 8, 8, 13, 13];
        for (int i = 0; i < widths.Length; i++)
            sheetSb.Append($"<col min=\"{i + 1}\" max=\"{i + 1}\" width=\"{widths[i]}\" customWidth=\"1\"/>");
        sheetSb.Append("</cols><sheetData>");
        for (int r = 0; r < rows.Length; r++)
        {
            sheetSb.Append($"<row r=\"{r + 1}\">");
            for (int c = 0; c < rows[r].Length; c++)
            {
                var v = rows[r][c];
                if (string.IsNullOrEmpty(v)) continue;
                var si = GetSs(v);
                var styleAttr = r == 0 ? " s=\"1\"" : "";
                sheetSb.Append($"<c r=\"{cols[c]}{r + 1}\" t=\"s\"{styleAttr}><v>{si}</v></c>");
            }
            sheetSb.Append("</row>");
        }
        sheetSb.Append("</sheetData></worksheet>");

        var ssSb = new System.Text.StringBuilder();
        ssSb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
        ssSb.Append($"<sst xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" count=\"{sharedStrings.Count}\" uniqueCount=\"{sharedStrings.Count}\">");
        foreach (var s in sharedStrings)
            ssSb.Append($"<si><t>{Esc(s)}</t></si>");
        ssSb.Append("</sst>");

        const string contentTypes =
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
            "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">" +
            "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>" +
            "<Default Extension=\"xml\" ContentType=\"application/xml\"/>" +
            "<Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/>" +
            "<Override PartName=\"/xl/worksheets/sheet1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/>" +
            "<Override PartName=\"/xl/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml\"/>" +
            "<Override PartName=\"/xl/sharedStrings.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sharedStrings+xml\"/>" +
            "</Types>";

        const string rootRels =
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
            "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
            "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"xl/workbook.xml\"/>" +
            "</Relationships>";

        const string workbook =
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
            "<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\">" +
            "<sheets><sheet name=\"Subscribers\" sheetId=\"1\" r:id=\"rId1\"/></sheets>" +
            "</workbook>";

        const string wbRels =
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
            "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
            "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet1.xml\"/>" +
            "<Relationship Id=\"rId2\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles\" Target=\"styles.xml\"/>" +
            "<Relationship Id=\"rId3\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/sharedStrings\" Target=\"sharedStrings.xml\"/>" +
            "</Relationships>";

        const string styles =
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
            "<styleSheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">" +
            "<fonts count=\"2\">" +
            "<font><sz val=\"11\"/><name val=\"Calibri\"/></font>" +
            "<font><b/><sz val=\"11\"/><name val=\"Calibri\"/></font>" +
            "</fonts>" +
            "<fills count=\"2\">" +
            "<fill><patternFill patternType=\"none\"/></fill>" +
            "<fill><patternFill patternType=\"gray125\"/></fill>" +
            "</fills>" +
            "<borders count=\"1\"><border><left/><right/><top/><bottom/><diagonal/></border></borders>" +
            "<cellStyleXfs count=\"1\"><xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\"/></cellStyleXfs>" +
            "<cellXfs count=\"2\">" +
            "<xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\"/>" +
            "<xf numFmtId=\"0\" fontId=\"1\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyFont=\"1\"/>" +
            "</cellXfs>" +
            "</styleSheet>";

        using var ms = new MemoryStream();
        using (var zip = new System.IO.Compression.ZipArchive(ms, System.IO.Compression.ZipArchiveMode.Create, leaveOpen: true))
        {
            void Add(string name, string content)
            {
                var entry = zip.CreateEntry(name, System.IO.Compression.CompressionLevel.Optimal);
                using var sw = new StreamWriter(entry.Open(), new System.Text.UTF8Encoding(false));
                sw.Write(content);
            }
            Add("[Content_Types].xml", contentTypes);
            Add("_rels/.rels", rootRels);
            Add("xl/workbook.xml", workbook);
            Add("xl/_rels/workbook.xml.rels", wbRels);
            Add("xl/styles.xml", styles);
            Add("xl/sharedStrings.xml", ssSb.ToString());
            Add("xl/worksheets/sheet1.xml", sheetSb.ToString());
        }
        return ms.ToArray();
    }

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
