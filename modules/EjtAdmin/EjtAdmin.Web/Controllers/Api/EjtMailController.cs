using System.Net;
using System.Net.Mail;
using EjtAdmin.Application.Common.Interfaces;
using EjtAdmin.Infrastructure.Storage;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Npgsql;

namespace EjtAdmin.Web.Controllers.Api;

[Authorize, ApiController, TypeFilter(typeof(EjtAccess))]
[Route("api/v1/ejt/mail")]
public sealed class EjtMailController(NpgsqlDataSource source, PgEjtIssueStore store,
    EjtOperation operation, IEjtHtmlSanitizer sanitizer) : ControllerBase
{
    public sealed record Blast(int IssueId, Guid RequestKey, string[] Recipients);

    [HttpPost]
    public async Task<IActionResult> Queue(Blast request, CancellationToken ct)
    {
        if (request.RequestKey == Guid.Empty || request.Recipients is not { Length: > 0 and <= 100 })
            return BadRequest("Provide a request identifier and 1–100 recipients.");
        var addresses = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var value in request.Recipients)
        {
            if (!MailAddress.TryCreate(value, out var address) || address.Address != value ||
                value.IndexOfAny(['\r','\n',',',';']) >= 0)
                return BadRequest("Enter individual email addresses without display names.");
            addresses.Add(address.Address);
        }
        var issue = await store.GetByIdAsync(request.IssueId);
        if (issue?.Status != Domain.Enums.EjtStatus.Approved) return BadRequest("Choose an approved issue.");
        var subject = $"{issue.IssueNo} — {issue.IssueName}".ReplaceLineEndings(" ");
        var body = $"<h1>{WebUtility.HtmlEncode(subject)}</h1><h2>{WebUtility.HtmlEncode(issue.Title)}</h2>"
            + $"<p>{WebUtility.HtmlEncode(issue.Citation)} · {WebUtility.HtmlEncode(issue.Court)}</p>"
            + sanitizer.Sanitize(issue.Subject) + sanitizer.Sanitize(issue.Headnotes) + sanitizer.Sanitize(issue.JudgmentHtml);
        await using var cmd = source.CreateCommand("""
            WITH batch AS (
              INSERT INTO ejt.email_blasts(issue_id,request_key,subject,body_html,queued_by)
              VALUES ($1,$2,$3,$4,$5) ON CONFLICT (request_key) DO NOTHING RETURNING id
            )
            INSERT INTO ejt.email_deliveries(blast_id,recipient)
            SELECT batch.id,r.address FROM batch CROSS JOIN unnest($6::text[]) AS r(address)
            """);
        cmd.Parameters.AddWithValue(request.IssueId);
        cmd.Parameters.AddWithValue(request.RequestKey);
        cmd.Parameters.AddWithValue(subject);
        cmd.Parameters.AddWithValue(body);
        cmd.Parameters.AddWithValue(operation.Actor);
        cmd.Parameters.AddWithValue(addresses.ToArray());
        var count = await cmd.ExecuteNonQueryAsync(ct);
        return Ok(new { queued = count });
    }

    [HttpGet]
    public async Task<IActionResult> Deliveries(CancellationToken ct)
    {
        await using var cmd = source.CreateCommand("""
            SELECT i.issue_no,b.queued_at,d.status,count(*) FROM ejt.email_blasts b
            JOIN ejt.issues i ON i.id=b.issue_id JOIN ejt.email_deliveries d ON d.blast_id=b.id
            GROUP BY b.id,i.issue_no,d.status ORDER BY b.queued_at DESC LIMIT 30
            """);
        var rows = new List<object>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
            rows.Add(new { issue = reader.GetString(0), queued = reader.GetDateTime(1), status = reader.GetString(2), count = reader.GetInt64(3) });
        return Ok(rows);
    }
}
