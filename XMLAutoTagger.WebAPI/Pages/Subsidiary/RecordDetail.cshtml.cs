using System;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace XMLAutoTagger.WebAPI.Pages.Subsidiary
{
    public class RecordDetailModel : PageModel
    {
        public Guid Id { get; private set; }
        public void OnGet(Guid id) => Id = id;
    }
}
