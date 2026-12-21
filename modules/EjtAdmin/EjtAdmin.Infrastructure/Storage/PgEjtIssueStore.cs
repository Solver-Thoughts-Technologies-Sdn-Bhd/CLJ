using System.Text.Json;
using System.Text.Json.Serialization;
using EjtAdmin.Application.Common;
using EjtAdmin.Application.Common.Interfaces;
using EjtAdmin.Application.Features.EjtIssues;
using EjtAdmin.Domain.Entities;
using EjtAdmin.Domain.Enums;
using Npgsql;

namespace EjtAdmin.Infrastructure.Storage;

// Set by the API after checking the authenticated user and the screen permission.
public sealed class EjtOperation
{
    public Guid Actor { get; set; }
    public long Revision { get; set; }
}

public sealed class PgEjtIssueStore(NpgsqlDataSource source, EjtOperation operation)
    : IEjtIssueStore, IEjtWorkflowAdapter
{
    private static readonly JsonSerializerOptions Columns = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        Converters = { new JsonStringEnumConverter() }
    };

    private static EjtIssue Read(string json) => JsonSerializer.Deserialize<EjtIssue>(json, Columns)!;

    public async Task<IReadOnlyList<EjtIssue>> GetAllAsync(EjtStatus? status = null, string? query = null, int? year = null)
    {
        await using var cmd = source.CreateCommand(
            "SELECT row_to_json(s)::text FROM ejt.search_issues($1::text,$2::text,$3::int) s ORDER BY issue_date DESC,id DESC");
        Bind(cmd, status?.ToString(), query, year);
        await using var reader = await cmd.ExecuteReaderAsync();
        var list = new List<EjtIssue>();
        while (await reader.ReadAsync()) list.Add(Read(reader.GetString(0)));
        return list;
    }

    public async Task<EjtIssue?> GetByIdAsync(int id)
    {
        await using var cmd = source.CreateCommand("SELECT row_to_json(d)::text FROM ejt.issue_detail d WHERE id=$1");
        Bind(cmd, id);
        return await cmd.ExecuteScalarAsync() is string json ? Read(json) : null;
    }

    public async Task<(byte[] Data, string Name)?> PdfAsync(int id)
    {
        await using var cmd = source.CreateCommand("""
            SELECT pdf_bytes,original_file_name FROM ejt.issues
            WHERE id=$1 AND deleted_at IS NULL AND pdf_bytes IS NOT NULL
            """);
        Bind(cmd, id);
        await using var reader = await cmd.ExecuteReaderAsync();
        if (!await reader.ReadAsync()) return null;
        return (reader.GetFieldValue<byte[]>(0), reader.IsDBNull(1) ? $"ejt_{id}.pdf" : reader.GetString(1));
    }

    public Task<ServiceResult<EjtIssue>> CreateAsync(CreateEjtRequest r, string? createdByName = null)
    {
        if (!r.IssueDate.HasValue || r.IssueDate.Value.Year != r.Year)
            return Task.FromResult(ServiceResult<EjtIssue>.Fail("Issue date and year must agree."));
        return WriteAsync(null, """
            INSERT INTO ejt.issues(issue_date,year,issue_no,issue_name,note,created_by_name,created_by)
            VALUES($1,$2,$3,$4,$5,$6,$7) RETURNING id
            """, DateOnly.FromDateTime(r.IssueDate.Value), r.Year, r.IssueNo?.Trim(),
            r.IssueName?.Trim(), r.Note?.Trim(), createdByName ?? "User", operation.Actor);
    }

    public Task<ServiceResult<EjtIssue>> SaveContentAsync(int id, ExtractedEjtData data,
        string? originalFileName = null, byte[]? pdfBytes = null)
    {
        var json = JsonSerializer.SerializeToNode(data, JsonSerializerOptions.Web)!.AsObject();
        if (data.Warnings != null) json["warnings"] = JsonSerializer.SerializeToNode(data.Warnings);
        if (data.SubjectSections != null) json["subjectSections"] = JsonSerializer.SerializeToNode(data.SubjectSections);
        return WriteAsync(id, "SELECT ejt.save_content($1,$2,$3::jsonb,$4,$5::text,$6::bytea)",
            id, operation.Revision, json.ToJsonString(), operation.Actor, originalFileName, pdfBytes);
    }

    public Task<ServiceResult<EjtIssue>> SubmitForReviewAsync(int id) => Transition(id, "submit");
    public Task<ServiceResult<EjtIssue>> RequestChangesAsync(int id, string? comment) => Transition(id, "return", comment);
    public Task<ServiceResult<EjtIssue>> ApproveAsync(int id) => Transition(id, "approve");
    public Task<ServiceResult<EjtIssue>> DeleteAsync(int id) => Transition(id, "delete");

    private Task<ServiceResult<EjtIssue>> Transition(int id, string action, string? comment = null) =>
        WriteAsync(id, "SELECT ejt.workflow($1,$2,$3,$4,$5::text)", id, operation.Revision, action, operation.Actor, comment);

    private static void Bind(NpgsqlCommand cmd, params object?[] args)
    {
        foreach (var value in args) cmd.Parameters.Add(new NpgsqlParameter { Value = value ?? DBNull.Value });
    }

    private async Task<ServiceResult<EjtIssue>> WriteAsync(int? id, string sql, params object?[] args)
    {
        await using var conn = await source.OpenConnectionAsync();
        await using var tx = await conn.BeginTransactionAsync();
        try
        {
            await using var cmd = new NpgsqlCommand(sql, conn, tx);
            Bind(cmd, args);
            var result = await cmd.ExecuteScalarAsync();
            var key = id ?? (int)result!;
            await using var read = new NpgsqlCommand("""
                SELECT row_to_json(s)::text FROM ejt.issue_summary s WHERE id=$1
                """, conn, tx);
            Bind(read, key);
            // A successful soft delete removes this issue from the active summary.
            var issue = await read.ExecuteScalarAsync() is string json ? Read(json) : new EjtIssue { Id = key };
            await tx.CommitAsync();
            return ServiceResult<EjtIssue>.Ok(issue);
        }
        catch (PostgresException ex) when (ex.SqlState is "23505" or "23503" or "23514" or "P0001")
        {
            return ServiceResult<EjtIssue>.Fail(ex.SqlState switch
            {
                "23505" => "That issue number already exists.",
                "23503" => "Select a valid template.",
                "23514" => "Check the issue fields, extracted content and template.",
                _ => ex.MessageText + ". Refresh before retrying."
            });
        }
    }
}
