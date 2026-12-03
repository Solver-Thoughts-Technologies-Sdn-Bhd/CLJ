using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using XMLAutoTagger.Application.Common.Interfaces;
using XMLAutoTagger.Application.Features.LegalPdf.DTOs;

namespace XMLAutoTagger.WebAPI.Pages.Legal
{
    public class DetailsModel : PageModel
    {
        private readonly ILegalWorkspaceService _workspace;
        public DetailsModel(ILegalWorkspaceService workspace) => _workspace = workspace;
        public CaseDetailsResultDto Details { get; private set; } = null!;

        public IActionResult OnGet(int id)
        {
            var data = _workspace.GetCaseDetails(id);
            if (data == null) return NotFound();
            Details = data;
            return Page();
        }
    }
}
