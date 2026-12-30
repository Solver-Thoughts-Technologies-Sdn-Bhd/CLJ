using Microsoft.AspNetCore.Mvc.RazorPages;

namespace TemplateHub.Web.Pages.TemplateHub;

public class EditorModel : PageModel
{
    public Guid? TemplateId { get; set; }
    public void OnGet(Guid? id = null) => TemplateId = id;
}
