using EjtAdmin.Application.Common.Interfaces;
using EjtAdmin.Application.Features.EjtIssues;

namespace EjtAdmin.Infrastructure.Storage;

public class StaticTemplateService : IEjtTemplateService
{
    private static readonly IReadOnlyList<WebpageTemplate> Templates = new List<WebpageTemplate>
    {
        new("standard", "Standard Legal Format", "Serif, justified text, classic law-report look.", "jt-standard"),
        new("compact",  "Compact Format",        "Smaller type and tight spacing for long judgments.", "jt-compact"),
        new("modern",   "Modern Reader Format",  "Sans-serif, generous line height for screen reading.", "jt-modern")
    };

    public IReadOnlyList<WebpageTemplate> GetAll() => Templates;
    public WebpageTemplate? Find(string? id) => Templates.FirstOrDefault(t => t.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
}
