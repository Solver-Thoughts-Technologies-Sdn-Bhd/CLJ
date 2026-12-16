using System;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace XMLAutoTagger.WebAPI.Pages.CaseLaw
{
    [Authorize]
    public class RecordDetailModel : PageModel
    {
        public Guid Id { get; set; }
        public void OnGet(Guid id) => Id = id;
    }
}
