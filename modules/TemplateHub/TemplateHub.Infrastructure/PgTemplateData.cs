using System.Text.Json;
using System.Text.Json.Serialization;
using Npgsql;
using NpgsqlTypes;
using TemplateHub.Application;
using TemplateHub.Domain;

namespace TemplateHub.Infrastructure;

public class PgTemplateData(NpgsqlDataSource ds) : ITemplateData
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private static Template ReadTemplate(NpgsqlDataReader r)
    {
        var blocks = JsonSerializer.Deserialize<List<TemplateBlock>>(r.GetString(4), JsonOpts) ?? [];
        var design = JsonSerializer.Deserialize<TemplateDesign>(r.GetString(5), JsonOpts) ?? new TemplateDesign();
        return new Template
        {
            Id = r.GetGuid(0),
            Name = r.GetString(1),
            Type = Enum.TryParse<TemplateType>(r.GetString(2), true, out var tp) ? tp : TemplateType.Article,
            Status = Enum.TryParse<TemplateStatus>(r.GetString(3), true, out var st) ? st : TemplateStatus.Draft,
            Blocks = blocks,
            Design = design,
            IsDeleted = r.GetBoolean(6),
            CreatedBy = r.GetString(7),
            CreatedAt = r.GetDateTime(8),
            UpdatedAt = r.GetDateTime(9)
        };
    }

    public async Task<List<Template>> GetTemplatesAsync(string? query = null, TemplateType? type = null, TemplateStatus? status = null, string? sort = null)
    {
        var conditions = new List<string> { "is_deleted = false" };
        await using var cmd = ds.CreateCommand();

        if (type.HasValue)
        {
            conditions.Add("type = @type");
            cmd.Parameters.AddWithValue("type", type.Value.ToString());
        }
        if (status.HasValue)
        {
            conditions.Add("status = @status");
            cmd.Parameters.AddWithValue("status", status.Value.ToString());
        }
        if (!string.IsNullOrWhiteSpace(query))
        {
            conditions.Add("name ILIKE @q");
            cmd.Parameters.AddWithValue("q", $"%{query.Trim()}%");
        }

        var orderBy = (sort ?? "updated").ToLowerInvariant() switch
        {
            "name" => "name ASC",
            "status" => "status ASC, updated_at DESC",
            _ => "updated_at DESC"
        };

        cmd.CommandText = $"""
            SELECT id, name, type, status, blocks::text, design::text, is_deleted, created_by, created_at, updated_at
            FROM templatehub.templates
            WHERE {string.Join(" AND ", conditions)}
            ORDER BY {orderBy}
            """;

        var list = new List<Template>();
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync())
            list.Add(ReadTemplate(r));
        return list;
    }

    public async Task<Template?> GetTemplateAsync(Guid id)
    {
        await using var cmd = ds.CreateCommand("""
            SELECT id, name, type, status, blocks::text, design::text, is_deleted, created_by, created_at, updated_at
            FROM templatehub.templates
            WHERE id = @id AND is_deleted = false
            """);
        cmd.Parameters.AddWithValue("id", id);
        await using var r = await cmd.ExecuteReaderAsync();
        return await r.ReadAsync() ? ReadTemplate(r) : null;
    }

    public async Task<Dictionary<string, int>> GetTabCountsAsync()
    {
        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            ["all"] = 0, ["active"] = 0, ["draft"] = 0, ["inactive"] = 0, ["archived"] = 0
        };
        await using var cmd = ds.CreateCommand("""
            SELECT lower(status), count(*)::int
            FROM templatehub.templates
            WHERE is_deleted = false
            GROUP BY lower(status)
            """);
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync())
        {
            var key = r.GetString(0);
            var cnt = r.GetInt32(1);
            counts[key] = cnt;
            counts["all"] += cnt;
        }
        return counts;
    }

    public async Task InsertTemplateAsync(Template t)
    {
        await using var cmd = ds.CreateCommand("""
            INSERT INTO templatehub.templates (id, name, type, status, blocks, design, is_deleted, created_by, created_at, updated_at)
            VALUES (@id, @name, @type, @status, @blocks::jsonb, @design::jsonb, false, @by, @cat, @uat)
            """);
        cmd.Parameters.AddWithValue("id", t.Id);
        cmd.Parameters.AddWithValue("name", t.Name);
        cmd.Parameters.AddWithValue("type", t.Type.ToString());
        cmd.Parameters.AddWithValue("status", t.Status.ToString());
        cmd.Parameters.Add(new NpgsqlParameter("blocks", NpgsqlDbType.Jsonb) { Value = JsonSerializer.Serialize(t.Blocks, JsonOpts) });
        cmd.Parameters.Add(new NpgsqlParameter("design", NpgsqlDbType.Jsonb) { Value = JsonSerializer.Serialize(t.Design, JsonOpts) });
        cmd.Parameters.AddWithValue("by", t.CreatedBy);
        cmd.Parameters.AddWithValue("cat", t.CreatedAt);
        cmd.Parameters.AddWithValue("uat", t.UpdatedAt);
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task<bool> UpdateTemplateAsync(Template t)
    {
        await using var cmd = ds.CreateCommand("""
            UPDATE templatehub.templates
            SET name = @name, type = @type, status = @status, blocks = @blocks::jsonb, design = @design::jsonb, updated_at = @uat
            WHERE id = @id AND is_deleted = false
            """);
        cmd.Parameters.AddWithValue("id", t.Id);
        cmd.Parameters.AddWithValue("name", t.Name);
        cmd.Parameters.AddWithValue("type", t.Type.ToString());
        cmd.Parameters.AddWithValue("status", t.Status.ToString());
        cmd.Parameters.Add(new NpgsqlParameter("blocks", NpgsqlDbType.Jsonb) { Value = JsonSerializer.Serialize(t.Blocks, JsonOpts) });
        cmd.Parameters.Add(new NpgsqlParameter("design", NpgsqlDbType.Jsonb) { Value = JsonSerializer.Serialize(t.Design, JsonOpts) });
        cmd.Parameters.AddWithValue("uat", t.UpdatedAt);
        return await cmd.ExecuteNonQueryAsync() > 0;
    }

    public async Task<bool> UpdateStatusAsync(Guid id, TemplateStatus status)
    {
        await using var cmd = ds.CreateCommand("UPDATE templatehub.templates SET status = @status, updated_at = now() WHERE id = @id AND is_deleted = false");
        cmd.Parameters.AddWithValue("id", id);
        cmd.Parameters.AddWithValue("status", status.ToString());
        return await cmd.ExecuteNonQueryAsync() > 0;
    }

    public async Task<bool> SoftDeleteAsync(Guid id)
    {
        await using var cmd = ds.CreateCommand("UPDATE templatehub.templates SET is_deleted = true, updated_at = now() WHERE id = @id AND is_deleted = false");
        cmd.Parameters.AddWithValue("id", id);
        return await cmd.ExecuteNonQueryAsync() > 0;
    }

    public async Task<int> BulkUpdateStatusAsync(IEnumerable<Guid> ids, TemplateStatus status)
    {
        await using var cmd = ds.CreateCommand("UPDATE templatehub.templates SET status = @status, updated_at = now() WHERE id = ANY(@ids) AND is_deleted = false");
        cmd.Parameters.AddWithValue("status", status.ToString());
        cmd.Parameters.Add(new NpgsqlParameter("ids", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = ids.ToArray() });
        return await cmd.ExecuteNonQueryAsync();
    }

    public async Task<int> BulkSoftDeleteAsync(IEnumerable<Guid> ids)
    {
        await using var cmd = ds.CreateCommand("UPDATE templatehub.templates SET is_deleted = true, updated_at = now() WHERE id = ANY(@ids) AND is_deleted = false");
        cmd.Parameters.Add(new NpgsqlParameter("ids", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = ids.ToArray() });
        return await cmd.ExecuteNonQueryAsync();
    }

    public async Task<List<SavedView>> GetViewsAsync()
    {
        var list = new List<SavedView>();
        await using var cmd = ds.CreateCommand("SELECT id, name, tab, type_filter, sort_by, created_by, created_at FROM templatehub.saved_views ORDER BY created_at ASC");
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync())
            list.Add(new SavedView { Id = r.GetGuid(0), Name = r.GetString(1), Tab = r.GetString(2), TypeFilter = r.GetString(3), SortBy = r.GetString(4), CreatedBy = r.GetString(5), CreatedAt = r.GetDateTime(6) });
        return list;
    }

    public async Task InsertViewAsync(SavedView v)
    {
        await using var cmd = ds.CreateCommand("INSERT INTO templatehub.saved_views (id, name, tab, type_filter, sort_by, created_by, created_at) VALUES (@id, @name, @tab, @type, @sort, @by, @cat)");
        cmd.Parameters.AddWithValue("id", v.Id);
        cmd.Parameters.AddWithValue("name", v.Name);
        cmd.Parameters.AddWithValue("tab", v.Tab);
        cmd.Parameters.AddWithValue("type", v.TypeFilter);
        cmd.Parameters.AddWithValue("sort", v.SortBy);
        cmd.Parameters.AddWithValue("by", v.CreatedBy);
        cmd.Parameters.AddWithValue("cat", v.CreatedAt);
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task<bool> DeleteViewAsync(Guid id)
    {
        await using var cmd = ds.CreateCommand("DELETE FROM templatehub.saved_views WHERE id = @id");
        cmd.Parameters.AddWithValue("id", id);
        return await cmd.ExecuteNonQueryAsync() > 0;
    }

    public async Task<List<ScenarioRef>> GetScenariosAsync()
    {
        var list = new List<ScenarioRef>();
        await using var cmd = ds.CreateCommand("SELECT id, name, template_id, created_at FROM templatehub.scenarios ORDER BY name ASC");
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync())
            list.Add(new ScenarioRef { Id = r.GetGuid(0), Name = r.GetString(1), TemplateId = r.IsDBNull(2) ? null : r.GetGuid(2), CreatedAt = r.GetDateTime(3) });
        return list;
    }

    public async Task AddAuditAsync(TemplateAuditEntry e)
    {
        await using var cmd = ds.CreateCommand("INSERT INTO templatehub.audit_entries (id, when_utc, actor, action, target, details) VALUES (@id, @at, @actor, @action, @target, @details)");
        cmd.Parameters.AddWithValue("id", e.Id);
        cmd.Parameters.AddWithValue("at", e.WhenUtc);
        cmd.Parameters.AddWithValue("actor", e.Actor);
        cmd.Parameters.AddWithValue("action", e.Action);
        cmd.Parameters.AddWithValue("target", e.Target);
        cmd.Parameters.AddWithValue("details", e.Details);
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task SeedIfEmptyAsync(IEnumerable<Template> templates, IEnumerable<SavedView> views, IEnumerable<ScenarioRef> scenarios)
    {
        await using var countCmd = ds.CreateCommand("SELECT count(*)::int FROM templatehub.templates");
        var count = (int)(await countCmd.ExecuteScalarAsync() ?? 0);
        if (count > 0) return;

        foreach (var t in templates)
            await InsertTemplateAsync(t);

        foreach (var v in views)
            await InsertViewAsync(v);

        foreach (var s in scenarios)
        {
            await using var cmd = ds.CreateCommand("INSERT INTO templatehub.scenarios (id, name, template_id, created_at) VALUES (@id, @name, @tid, @cat)");
            cmd.Parameters.AddWithValue("id", s.Id);
            cmd.Parameters.AddWithValue("name", s.Name);
            cmd.Parameters.AddWithValue("tid", (object?)s.TemplateId ?? DBNull.Value);
            cmd.Parameters.AddWithValue("cat", s.CreatedAt);
            await cmd.ExecuteNonQueryAsync();
        }
    }
}
