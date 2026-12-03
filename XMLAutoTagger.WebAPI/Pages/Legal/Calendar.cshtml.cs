using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using XMLAutoTagger.Application.Common.Interfaces;
using XMLAutoTagger.Application.Features.LegalPdf.DTOs;

namespace XMLAutoTagger.WebAPI.Pages.Legal
{
    public class CalendarModel : PageModel
    {
        private readonly ILegalWorkspaceService _workspace;
        public CalendarModel(ILegalWorkspaceService workspace) => _workspace = workspace;
        public CalendarWorkspaceResultDto Data { get; private set; } = null!;

        public IActionResult OnGet(int? year = null, int? month = null)
        {
            if (year is < 1900 or > 2100 || month is < 1 or > 12)
            {
                return BadRequest("Invalid calendar month.");
            }
            Data = _workspace.GetCalendar(year, month);
            return Page();
        }
    }
}
