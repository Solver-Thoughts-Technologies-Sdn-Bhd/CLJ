using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace XMLAutoTagger.WebAPI.Pages.Legal
{
    public class DashboardModel : PageModel
    {
        public IActionResult OnGet() => Redirect("/CaseLaw/Dashboard");
    }
}
