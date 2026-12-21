using Microsoft.AspNetCore.Mvc.RazorPages;

namespace EjtAdmin.Web.Pages.Ejt;

public class ApprovalDetailModel : PageModel
{
    public int Id { get; set; }
    public void OnGet(int id) => Id = id;
}
