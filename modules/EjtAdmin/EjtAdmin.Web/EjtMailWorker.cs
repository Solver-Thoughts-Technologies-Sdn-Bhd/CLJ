using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;
using XMLAutoTagger.Application.Common.Interfaces;
using XMLAutoTagger.Application.Common.Models.Communication;

namespace EjtAdmin.Web;

// Claim one delivery atomically across replicas. Never blindly re-send an
// interrupted SMTP attempt. An operator must reconcile uncertain deliveries.
public sealed class EjtMailWorker(NpgsqlDataSource source, IServiceScopeFactory scopes,
    ILogger<EjtMailWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (!await DispatchAsync(stoppingToken))
                    await Task.Delay(TimeSpan.FromSeconds(10), stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                logger.LogError(ex, "e-JT mail queue unavailable. Check the e-JT installation and delivery status.");
                await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
            }
        }
    }

    public async Task<bool> DispatchAsync(CancellationToken ct)
    {
        await using var claim = source.CreateCommand("""
            WITH candidate AS (
                SELECT id FROM ejt.email_deliveries WHERE status='Pending' AND next_attempt_at<=now()
                ORDER BY next_attempt_at,id LIMIT 1 FOR UPDATE SKIP LOCKED
            )
            UPDATE ejt.email_deliveries d SET status='Sending',claimed_at=now(),attempts=attempts+1
            FROM candidate c,ejt.email_blasts b,ejt.issues i
            WHERE d.id=c.id AND b.id=d.blast_id AND b.issue_id=i.id AND i.status='Approved' AND i.deleted_at IS NULL
            RETURNING d.id,d.recipient,b.subject,b.body_html
            """);
        long id;
        EmailRequest message;
        await using (var row = await claim.ExecuteReaderAsync(ct))
        {
            if (!await row.ReadAsync(ct)) return false;
            id = row.GetInt64(0);
            message = new EmailRequest { To = row.GetString(1), Subject = row.GetString(2), Body = row.GetString(3), IsHtml = true };
        }
        await using var scope = scopes.CreateAsyncScope();
        var result = await scope.ServiceProvider.GetRequiredService<ICommunicationService>().SendEmailAsync(message, ct);
        await using var finish = source.CreateCommand("""
            UPDATE ejt.email_deliveries SET status=CASE WHEN $2 THEN 'Sent' ELSE 'Failed' END,
              sent_at=CASE WHEN $2 THEN now() END,last_error=NULLIF($3,''),provider_message_id=NULLIF($4,'')
            WHERE id=$1 AND status='Sending'
            """);
        finish.Parameters.AddWithValue(id);
        finish.Parameters.AddWithValue(result.Success);
        finish.Parameters.AddWithValue(result.ErrorMessage ?? "");
        finish.Parameters.AddWithValue(result.MessageId ?? "");
        await finish.ExecuteNonQueryAsync(CancellationToken.None);
        return true;
    }
}
