using EjtAdmin.Application.Common.Interfaces;
using EjtAdmin.Application.Features.EjtIssues;
using Npgsql;

namespace EjtAdmin.Infrastructure.Storage;

// The template contract is synchronous. Load the small catalogue once per
// request so changes are visible on the next preview without a restart.
public sealed class PgEjtTemplates(NpgsqlDataSource source) : IEjtTemplateService
{
    private IReadOnlyList<WebpageTemplate>? templates;

    public IReadOnlyList<WebpageTemplate> GetAll()
    {
        if (templates != null) return templates;
        using var cmd = source.CreateCommand("""
            SELECT id,name,description,css_class FROM ejt.templates
            ORDER BY (id='standard') DESC,id
            """);
        using var reader = cmd.ExecuteReader();
        var rows = new List<WebpageTemplate>();
        while (reader.Read())
            rows.Add(new(reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetString(3)));
        return templates = rows;
    }

    public WebpageTemplate? Find(string? id) =>
        GetAll().FirstOrDefault(t => t.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
}
