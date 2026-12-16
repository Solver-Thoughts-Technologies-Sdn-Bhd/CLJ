using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace XMLAutoTagger.WebAPI.Pages.CaseLaw
{
    [Authorize]
    public class RecordsModel : PageModel
    {
        public void OnGet()
        {
        }
    }
}
