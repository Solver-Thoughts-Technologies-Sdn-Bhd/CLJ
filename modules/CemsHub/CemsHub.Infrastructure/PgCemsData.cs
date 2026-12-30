using System.Text.Json;
using CemsHub.Application;
using CemsHub.Domain;
using Npgsql;
using NpgsqlTypes;

namespace CemsHub.Infrastructure;

/// <summary>
/// Standalone Npgsql repository for the cems.* schema (all UUID primary keys).
/// Keeps CemsHub 100% decoupled from XMLAutoTagger's EF DbContext so it can be extracted as a microservice anytime.
/// </summary>
public class PgCemsData(NpgsqlDataSource ds) : ICemsData
{
    private static readonly JsonSerializerOptions JsonOpts = new();

    private static Subscriber ReadSubscriber(NpgsqlDataReader r)
    {
        var itemsJson = r.GetString(6);
        var parsed = JsonSerializer.Deserialize<Dictionary<SubscriptionItem, ItemState>>(itemsJson, JsonOpts) ?? new();
        foreach (var i in Enum.GetValues<SubscriptionItem>())
            if (!parsed.ContainsKey(i)) parsed[i] = ItemState.NotSelected;

        return new Subscriber
        {
            Id = r.GetGuid(0),
            FullName = r.GetString(1),
            Email = r.GetString(2),
            Organisation = r.GetString(3),
            Phone = r.GetString(4),
            Status = Enum.TryParse<UserStatus>(r.GetString(5), true, out var st) ? st : UserStatus.Active,
            Items = parsed,
            IsDeleted = r.GetBoolean(7),
            CreatedAt = r.GetDateTime(8),
            UpdatedAt = r.GetDateTime(9)
        };
    }

    public async Task<List<Subscriber>> GetSubscribersAsync(string? query = null, UserStatus? status = null, SubscriptionItem? item = null, int? limit = null)
    {
        var conditions = new List<string> { "is_deleted = false" };
        await using var cmd = ds.CreateCommand();

        if (status.HasValue)
        {
            conditions.Add("status = @status");
            cmd.Parameters.AddWithValue("status", status.Value.ToString());
        }
        if (item.HasValue)
        {
            conditions.Add("items->>@item IN ('Subscribed', '1')");
            cmd.Parameters.AddWithValue("item", item.Value.ToString());
        }
        if (!string.IsNullOrWhiteSpace(query))
        {
            conditions.Add("(full_name ILIKE @q OR email ILIKE @q OR organisation ILIKE @q)");
            cmd.Parameters.AddWithValue("q", $"%{query.Trim()}%");
        }

        var limitSql = limit.HasValue && limit.Value > 0 ? $" LIMIT {limit.Value}" : "";
        cmd.CommandText = $"""
            SELECT id, full_name, email, organisation, phone, status, items::text, is_deleted, created_at, updated_at
            FROM cems.subscribers
            WHERE {string.Join(" AND ", conditions)}
            ORDER BY created_at DESC, full_name{limitSql}
            """;

        var list = new List<Subscriber>();
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync())
            list.Add(ReadSubscriber(r));
        return list;
    }

    public async Task<List<Subscriber>> GetOptedOutSubscribersAsync()
    {
        var list = new List<Subscriber>();
        await using var cmd = ds.CreateCommand("""
            SELECT id, full_name, email, organisation, phone, status, items::text, is_deleted, created_at, updated_at
            FROM cems.subscribers
            WHERE is_deleted = false AND (
                items->>'Prime' IN ('OptedOut', '2') OR
                items->>'Pulse' IN ('OptedOut', '2') OR
                items->>'OfficeUsers' IN ('OptedOut', '2') OR
                items->>'Subscribers' IN ('OptedOut', '2')
            )
            ORDER BY full_name
            """);
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync())
            list.Add(ReadSubscriber(r));
        return list;
    }

    public async Task<int> GetOptOutEventCountAsync()
    {
        await using var cmd = ds.CreateCommand("SELECT count(*)::int FROM cems.opt_outs");
        return (int)(await cmd.ExecuteScalarAsync() ?? 0);
    }

    public async Task<bool> EmailExistsAsync(string email, Guid excludeId)
    {
        await using var cmd = ds.CreateCommand("""
            SELECT EXISTS (
                SELECT 1 FROM cems.subscribers
                WHERE is_deleted = false AND lower(email) = lower(@email) AND id <> @excludeId
            )
            """);
        cmd.Parameters.AddWithValue("email", email);
        cmd.Parameters.AddWithValue("excludeId", excludeId);
        return (bool)(await cmd.ExecuteScalarAsync() ?? false);
    }

    public async Task<Subscriber?> GetSubscriberAsync(Guid id)
    {
        await using var cmd = ds.CreateCommand("""
            SELECT id, full_name, email, organisation, phone, status, items::text, is_deleted, created_at, updated_at
            FROM cems.subscribers
            WHERE id = @id AND is_deleted = false
            """);
        cmd.Parameters.AddWithValue("id", id);
        await using var r = await cmd.ExecuteReaderAsync();
        return await r.ReadAsync() ? ReadSubscriber(r) : null;
    }

    public async Task UpsertSubscriberAsync(Subscriber s, bool isNew)
    {
        var itemsJson = JsonSerializer.Serialize(s.Items, JsonOpts);
        if (isNew)
        {
            await using var cmd = ds.CreateCommand("""
                INSERT INTO cems.subscribers (id, full_name, email, organisation, phone, status, items, is_deleted, created_at, updated_at)
                VALUES (@id, @name, @email, @org, @phone, @status, @items::jsonb, false, @cat, @uat)
                """);
            cmd.Parameters.AddWithValue("id", s.Id);
            cmd.Parameters.AddWithValue("name", s.FullName);
            cmd.Parameters.AddWithValue("email", s.Email);
            cmd.Parameters.AddWithValue("org", s.Organisation);
            cmd.Parameters.AddWithValue("phone", s.Phone);
            cmd.Parameters.AddWithValue("status", s.Status.ToString());
            cmd.Parameters.Add(new NpgsqlParameter("items", NpgsqlDbType.Jsonb) { Value = itemsJson });
            cmd.Parameters.AddWithValue("cat", s.CreatedAt);
            cmd.Parameters.AddWithValue("uat", s.UpdatedAt);
            await cmd.ExecuteNonQueryAsync();
        }
        else
        {
            await using var cmd = ds.CreateCommand("""
                UPDATE cems.subscribers
                SET full_name = @name, email = @email, organisation = @org, phone = @phone,
                    status = @status, items = @items::jsonb, is_deleted = @del, updated_at = @uat
                WHERE id = @id
                """);
            cmd.Parameters.AddWithValue("id", s.Id);
            cmd.Parameters.AddWithValue("name", s.FullName);
            cmd.Parameters.AddWithValue("email", s.Email);
            cmd.Parameters.AddWithValue("org", s.Organisation);
            cmd.Parameters.AddWithValue("phone", s.Phone);
            cmd.Parameters.AddWithValue("status", s.Status.ToString());
            cmd.Parameters.Add(new NpgsqlParameter("items", NpgsqlDbType.Jsonb) { Value = itemsJson });
            cmd.Parameters.AddWithValue("del", s.IsDeleted);
            cmd.Parameters.AddWithValue("uat", s.UpdatedAt);
            await cmd.ExecuteNonQueryAsync();
        }
    }

    public async Task<HashSet<SubscriptionItem>> GetSuppressedAsync(string email)
    {
        var set = new HashSet<SubscriptionItem>();
        await using var cmd = ds.CreateCommand("SELECT item FROM cems.suppressions WHERE lower(email) = lower(@email)");
        cmd.Parameters.AddWithValue("email", email);
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync())
            if (Enum.TryParse<SubscriptionItem>(r.GetString(0), true, out var item)) set.Add(item);
        return set;
    }

    public async Task AddSuppressionsAsync(string email, IEnumerable<SubscriptionItem> items)
    {
        foreach (var item in items)
        {
            await using var cmd = ds.CreateCommand("""
                INSERT INTO cems.suppressions (email, item) VALUES (@email, @item)
                ON CONFLICT (email, item) DO NOTHING
                """);
            cmd.Parameters.AddWithValue("email", email.ToLowerInvariant());
            cmd.Parameters.AddWithValue("item", item.ToString());
            await cmd.ExecuteNonQueryAsync();
        }
    }

    public async Task<List<OptOutEntry>> GetOptOutsAsync()
    {
        var list = new List<OptOutEntry>();
        await using var cmd = ds.CreateCommand("SELECT id, occurred_at, email, scope, via FROM cems.opt_outs ORDER BY occurred_at DESC");
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync())
            list.Add(new OptOutEntry { Id = r.GetGuid(0), OccurredAt = r.GetDateTime(1), Email = r.GetString(2), Scope = r.GetString(3), Via = r.GetString(4) });
        return list;
    }

    public async Task AddOptOutAsync(OptOutEntry e)
    {
        await using var cmd = ds.CreateCommand("INSERT INTO cems.opt_outs (id, occurred_at, email, scope, via) VALUES (@id, @at, @email, @scope, @via)");
        cmd.Parameters.AddWithValue("id", e.Id);
        cmd.Parameters.AddWithValue("at", e.OccurredAt);
        cmd.Parameters.AddWithValue("email", e.Email);
        cmd.Parameters.AddWithValue("scope", e.Scope);
        cmd.Parameters.AddWithValue("via", e.Via);
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task AddAuditAsync(CemsAuditEntry e)
    {
        await using var cmd = ds.CreateCommand("INSERT INTO cems.audit_entries (id, when_utc, actor, action, target) VALUES (@id, @at, @actor, @action, @target)");
        cmd.Parameters.AddWithValue("id", e.Id);
        cmd.Parameters.AddWithValue("at", e.WhenUtc);
        cmd.Parameters.AddWithValue("actor", e.Actor);
        cmd.Parameters.AddWithValue("action", e.Action);
        cmd.Parameters.AddWithValue("target", e.Target);
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task<RuleSettings> GetRulesAsync()
    {
        await using var cmd = ds.CreateCommand("SELECT id, rule_key, block_disposable, hold_role_accounts, block_typos, updated_at FROM cems.rule_settings WHERE rule_key='default' LIMIT 1");
        await using var r = await cmd.ExecuteReaderAsync();
        if (await r.ReadAsync())
            return new RuleSettings
            {
                Id = r.GetGuid(0),
                RuleKey = r.GetString(1),
                BlockDisposable = r.GetBoolean(2),
                HoldRoleAccounts = r.GetBoolean(3),
                BlockTypos = r.GetBoolean(4),
                UpdatedAt = r.GetDateTime(5)
            };
        return new RuleSettings();
    }

    public async Task SaveRulesAsync(RuleSettings rules)
    {
        await using var cmd = ds.CreateCommand("""
            INSERT INTO cems.rule_settings (id, rule_key, block_disposable, hold_role_accounts, block_typos, updated_at)
            VALUES (@id, 'default', @d, @r, @t, now())
            ON CONFLICT (rule_key) DO UPDATE
            SET block_disposable = EXCLUDED.block_disposable,
                hold_role_accounts = EXCLUDED.hold_role_accounts,
                block_typos = EXCLUDED.block_typos,
                updated_at = now()
            """);
        cmd.Parameters.AddWithValue("id", rules.Id == Guid.Empty ? Guid.NewGuid() : rules.Id);
        cmd.Parameters.AddWithValue("d", rules.BlockDisposable);
        cmd.Parameters.AddWithValue("r", rules.HoldRoleAccounts);
        cmd.Parameters.AddWithValue("t", rules.BlockTypos);
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task<ImportJob?> GetImportJobAsync(Guid id)
    {
        await using var cmd = ds.CreateCommand("SELECT id, owner, file_name, stored_path, imported, rejected, errors, created_utc FROM cems.import_jobs WHERE id = @id");
        cmd.Parameters.AddWithValue("id", id);
        await using var r = await cmd.ExecuteReaderAsync();
        return await r.ReadAsync()
            ? new ImportJob { Id = r.GetGuid(0), Owner = r.GetString(1), FileName = r.GetString(2), StoredPath = r.GetString(3), Imported = r.GetInt32(4), Rejected = r.GetInt32(5), Errors = r.GetString(6), CreatedUtc = r.GetDateTime(7) }
            : null;
    }

    public async Task<bool> HasImportedAsync()
    {
        await using var cmd = ds.CreateCommand("SELECT EXISTS (SELECT 1 FROM cems.import_jobs WHERE imported > 0)");
        return (bool)(await cmd.ExecuteScalarAsync() ?? false);
    }

    public async Task AddImportJobAsync(ImportJob job)
    {
        await using var cmd = ds.CreateCommand("""
            INSERT INTO cems.import_jobs (id, owner, file_name, stored_path, imported, rejected, errors, created_utc)
            VALUES (@id, @owner, @fname, @path, @imp, @rej, @err, @at)
            """);
        cmd.Parameters.AddWithValue("id", job.Id);
        cmd.Parameters.AddWithValue("owner", job.Owner);
        cmd.Parameters.AddWithValue("fname", job.FileName);
        cmd.Parameters.AddWithValue("path", job.StoredPath);
        cmd.Parameters.AddWithValue("imp", job.Imported);
        cmd.Parameters.AddWithValue("rej", job.Rejected);
        cmd.Parameters.AddWithValue("err", job.Errors);
        cmd.Parameters.AddWithValue("at", job.CreatedUtc);
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task SeedIfEmptyAsync(IEnumerable<Subscriber> seedRows)
    {
        await using var countCmd = ds.CreateCommand("SELECT count(*)::int FROM cems.subscribers");
        var count = (int)(await countCmd.ExecuteScalarAsync() ?? 0);
        if (count > 0) return;

        foreach (var s in seedRows)
        {
            await UpsertSubscriberAsync(s, true);
            await AddSuppressionsAsync(s.Email, s.Items.Where(kv => kv.Value == ItemState.OptedOut).Select(kv => kv.Key));
        }
    }
}
