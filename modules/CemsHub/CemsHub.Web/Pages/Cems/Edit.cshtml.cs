using Microsoft.AspNetCore.Mvc.RazorPages;

namespace CemsHub.Web.Pages.Cems;

public class EditModel : PageModel
{
    public Guid? Id { get; set; }
    public void OnGet(Guid? id) => Id = id;
}
