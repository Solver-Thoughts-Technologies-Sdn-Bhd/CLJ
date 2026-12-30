using System.ComponentModel.DataAnnotations;
using TemplateHub.Domain;

namespace TemplateHub.Application;

public static class TemplateLabels
{
    public static string TypeKey(this TemplateType t) => t == TemplateType.LegalForm ? "legal" : t.ToString().ToLowerInvariant();
    public static string TypeLabel(this TemplateType t) => t == TemplateType.LegalForm ? "Legal Form" : t.ToString();
    public static string StatusKey(this TemplateStatus s) => s.ToString().ToLowerInvariant();
    public static string KindKey(this BlockKind k) => k.ToString().ToLowerInvariant();
    public static string FieldTypeKey(this FieldType f) => f.ToString().ToLowerInvariant();

    public static TemplateType ParseType(string? raw) => (raw ?? "").Trim().ToLowerInvariant() switch
    {
        "article" => TemplateType.Article,
        "bulletin" => TemplateType.Bulletin,
        "journal" => TemplateType.Journal,
        "legal" or "legalform" or "legal form" => TemplateType.LegalForm,
        "flowchart" => TemplateType.Flowchart,
        _ => TemplateType.Article
    };

    public static bool TryParseType(string? raw, out TemplateType type)
    {
        switch ((raw ?? "").Trim().ToLowerInvariant())
        {
            case "article": type = TemplateType.Article; return true;
            case "bulletin": type = TemplateType.Bulletin; return true;
            case "journal": type = TemplateType.Journal; return true;
            case "legal":
            case "legalform":
            case "legal form": type = TemplateType.LegalForm; return true;
            case "flowchart": type = TemplateType.Flowchart; return true;
            default: type = TemplateType.Article; return false;
        }
    }

    public static bool TryParseStatus(string? raw, out TemplateStatus status) =>
        Enum.TryParse(raw, true, out status);
}

public class CreateTemplateRequest
{
    [Required(ErrorMessage = "Enter a template name.")]
    [StringLength(200, MinimumLength = 2)]
    public string Name { get; set; } = "Untitled Template";
    public string Type { get; set; } = "article";
    public string Status { get; set; } = "draft";
    public List<TemplateBlock>? Blocks { get; set; }
    public TemplateDesign? Design { get; set; }
}

public class UpdateTemplateRequest
{
    [Required(ErrorMessage = "Enter a template name.")]
    [StringLength(200, MinimumLength = 2)]
    public string Name { get; set; } = "";
    public string Type { get; set; } = "article";
    public string? Status { get; set; }
    public List<TemplateBlock> Blocks { get; set; } = [];
    public TemplateDesign Design { get; set; } = new();
}

public record StatusUpdateRequest(string Status);
public record BulkTemplateRequest(List<Guid> Ids, string Action);

public class CreateViewRequest
{
    [Required(ErrorMessage = "Enter a view name.")]
    [StringLength(120, MinimumLength = 1)]
    public string Name { get; set; } = "";
    public string Tab { get; set; } = "all";
    public string Type { get; set; } = "all";
    public string Sort { get; set; } = "updated";
}

public record TemplateSummaryDto(
    Guid Id,
    string Name,
    string Type,
    string TypeLabel,
    string Status,
    int BlockCount,
    string CreatedBy,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    TemplateDesign Design);

public record TemplateDetailDto(
    Guid Id,
    string Name,
    string Type,
    string TypeLabel,
    string Status,
    List<TemplateBlock> Blocks,
    TemplateDesign Design,
    string CreatedBy,
    DateTime CreatedAt,
    DateTime UpdatedAt);

public interface ITemplateCurrentUser
{
    string Name { get; }
}

public interface ITemplateStarterFactory
{
    List<TemplateBlock> StarterBlocks(TemplateType type);
    TemplateDesign StarterDesign(TemplateType type);
}

public interface ITemplateData
{
    Task<List<Template>> GetTemplatesAsync(string? query = null, TemplateType? type = null, TemplateStatus? status = null, string? sort = null);
    Task<Template?> GetTemplateAsync(Guid id);
    Task<Dictionary<string, int>> GetTabCountsAsync();
    Task InsertTemplateAsync(Template t);
    Task<bool> UpdateTemplateAsync(Template t);
    Task<bool> UpdateStatusAsync(Guid id, TemplateStatus status);
    Task<bool> SoftDeleteAsync(Guid id);
    Task<int> BulkUpdateStatusAsync(IEnumerable<Guid> ids, TemplateStatus status);
    Task<int> BulkSoftDeleteAsync(IEnumerable<Guid> ids);
    Task<List<SavedView>> GetViewsAsync();
    Task InsertViewAsync(SavedView v);
    Task<bool> DeleteViewAsync(Guid id);
    Task<List<ScenarioRef>> GetScenariosAsync();
    Task AddAuditAsync(TemplateAuditEntry entry);
    Task SeedIfEmptyAsync(IEnumerable<Template> templates, IEnumerable<SavedView> views, IEnumerable<ScenarioRef> scenarios);
}

public interface ITemplateService
{
    Task<IReadOnlyList<TemplateSummaryDto>> SearchAsync(string? query = null, string? type = null, string? status = null, string? sort = null);
    Task<Dictionary<string, int>> GetTabCountsAsync();
    Task<TemplateDetailDto?> GetByIdAsync(Guid id);
    Task<TemplateDetailDto> CreateAsync(CreateTemplateRequest req);
    Task<TemplateDetailDto?> UpdateAsync(Guid id, UpdateTemplateRequest req);
    Task<bool> SetStatusAsync(Guid id, string status);
    Task<int> BulkAsync(BulkTemplateRequest req);
    Task<bool> DeleteAsync(Guid id);
    Task<IReadOnlyList<SavedView>> GetViewsAsync();
    Task<SavedView> CreateViewAsync(CreateViewRequest req);
    Task<bool> DeleteViewAsync(Guid id);
    Task<IReadOnlyList<ScenarioRef>> GetScenariosAsync();
    Task<TemplateDetailDto> DuplicateAsync(Guid id);
}

public class TemplateService(ITemplateData data, ITemplateStarterFactory starters, ITemplateCurrentUser user) : ITemplateService
{
    public async Task<IReadOnlyList<TemplateSummaryDto>> SearchAsync(string? query = null, string? type = null, string? status = null, string? sort = null)
    {
        TemplateType? t = !string.IsNullOrWhiteSpace(type) && !type.Equals("all", StringComparison.OrdinalIgnoreCase) && TemplateLabels.TryParseType(type, out var pt) ? pt : null;
        TemplateStatus? s = !string.IsNullOrWhiteSpace(status) && !status.Equals("all", StringComparison.OrdinalIgnoreCase) && TemplateLabels.TryParseStatus(status, out var ps) ? ps : null;
        var rows = await data.GetTemplatesAsync(query, t, s, sort);
        return rows.Select(x => new TemplateSummaryDto(
            x.Id, x.Name, x.Type.TypeKey(), x.Type.TypeLabel(), x.Status.StatusKey(),
            x.Blocks.Count, x.CreatedBy, x.CreatedAt, x.UpdatedAt, x.Design)).ToList();
    }

    public Task<Dictionary<string, int>> GetTabCountsAsync() => data.GetTabCountsAsync();

    public async Task<TemplateDetailDto?> GetByIdAsync(Guid id)
    {
        var t = await data.GetTemplateAsync(id);
        return t is null ? null : ToDetail(t);
    }

    public async Task<TemplateDetailDto> CreateAsync(CreateTemplateRequest req)
    {
        var type = TemplateLabels.ParseType(req.Type);
        var status = TemplateLabels.TryParseStatus(req.Status, out var st) ? st : TemplateStatus.Draft;
        var now = DateTime.UtcNow;
        var t = new Template
        {
            Id = Guid.NewGuid(),
            Name = req.Name.Trim(),
            Type = type,
            Status = status,
            Blocks = req.Blocks is { Count: > 0 } ? req.Blocks : starters.StarterBlocks(type),
            Design = req.Design ?? starters.StarterDesign(type),
            CreatedBy = user.Name,
            CreatedAt = now,
            UpdatedAt = now
        };
        await data.InsertTemplateAsync(t);
        await data.AddAuditAsync(new TemplateAuditEntry { Actor = user.Name, Action = "create", Target = t.Name, Details = t.Type.TypeLabel() });
        return ToDetail(t);
    }

    public async Task<TemplateDetailDto?> UpdateAsync(Guid id, UpdateTemplateRequest req)
    {
        var existing = await data.GetTemplateAsync(id);
        if (existing is null) return null;
        existing.Name = req.Name.Trim();
        existing.Type = TemplateLabels.ParseType(req.Type);
        if (!string.IsNullOrWhiteSpace(req.Status) && TemplateLabels.TryParseStatus(req.Status, out var st))
            existing.Status = st;
        existing.Blocks = req.Blocks ?? [];
        existing.Design = req.Design ?? new TemplateDesign();
        existing.UpdatedAt = DateTime.UtcNow;

        var ok = await data.UpdateTemplateAsync(existing);
        if (!ok) return null;
        await data.AddAuditAsync(new TemplateAuditEntry { Actor = user.Name, Action = "update", Target = existing.Name, Details = $"{existing.Blocks.Count} blocks" });
        return ToDetail(existing);
    }

    public async Task<bool> SetStatusAsync(Guid id, string status)
    {
        if (!TemplateLabels.TryParseStatus(status, out var st)) return false;
        var ok = await data.UpdateStatusAsync(id, st);
        if (ok) await data.AddAuditAsync(new TemplateAuditEntry { Actor = user.Name, Action = "status", Target = id.ToString(), Details = st.ToString() });
        return ok;
    }

    public async Task<int> BulkAsync(BulkTemplateRequest req)
    {
        if (req.Ids is not { Count: > 0 }) return 0;
        var action = (req.Action ?? "").Trim().ToLowerInvariant();
        int affected;
        if (action == "delete")
            affected = await data.BulkSoftDeleteAsync(req.Ids);
        else if (TemplateLabels.TryParseStatus(action, out var st))
            affected = await data.BulkUpdateStatusAsync(req.Ids, st);
        else
            return 0;

        if (affected > 0)
            await data.AddAuditAsync(new TemplateAuditEntry { Actor = user.Name, Action = $"bulk:{action}", Target = $"{affected} template(s)" });
        return affected;
    }

    public async Task<bool> DeleteAsync(Guid id)
    {
        var ok = await data.SoftDeleteAsync(id);
        if (ok) await data.AddAuditAsync(new TemplateAuditEntry { Actor = user.Name, Action = "delete", Target = id.ToString() });
        return ok;
    }

    public async Task<IReadOnlyList<SavedView>> GetViewsAsync() => await data.GetViewsAsync();

    public async Task<SavedView> CreateViewAsync(CreateViewRequest req)
    {
        var v = new SavedView
        {
            Id = Guid.NewGuid(),
            Name = req.Name.Trim(),
            Tab = string.IsNullOrWhiteSpace(req.Tab) ? "all" : req.Tab.Trim().ToLowerInvariant(),
            TypeFilter = string.IsNullOrWhiteSpace(req.Type) ? "all" : req.Type.Trim().ToLowerInvariant(),
            SortBy = string.IsNullOrWhiteSpace(req.Sort) ? "updated" : req.Sort.Trim().ToLowerInvariant(),
            CreatedBy = user.Name,
            CreatedAt = DateTime.UtcNow
        };
        await data.InsertViewAsync(v);
        return v;
    }

    public Task<bool> DeleteViewAsync(Guid id) => data.DeleteViewAsync(id);

    public async Task<IReadOnlyList<ScenarioRef>> GetScenariosAsync() => await data.GetScenariosAsync();

    public async Task<TemplateDetailDto> DuplicateAsync(Guid id)
    {
        var src = await data.GetTemplateAsync(id) ?? throw new KeyNotFoundException("Template not found.");
        var now = DateTime.UtcNow;
        var copy = new Template
        {
            Id = Guid.NewGuid(),
            Name = src.Name + " (Copy)",
            Type = src.Type,
            Status = TemplateStatus.Draft,
            Blocks = src.Blocks,
            Design = src.Design,
            CreatedBy = user.Name,
            CreatedAt = now,
            UpdatedAt = now
        };
        await data.InsertTemplateAsync(copy);
        await data.AddAuditAsync(new TemplateAuditEntry { Actor = user.Name, Action = "duplicate", Target = copy.Name, Details = $"From {src.Name}" });
        return ToDetail(copy);
    }

    private static TemplateDetailDto ToDetail(Template t) =>
        new(t.Id, t.Name, t.Type.TypeKey(), t.Type.TypeLabel(), t.Status.StatusKey(),
            t.Blocks, t.Design, t.CreatedBy, t.CreatedAt, t.UpdatedAt);
}
