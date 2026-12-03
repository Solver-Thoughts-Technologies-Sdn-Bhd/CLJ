using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using XMLAutoTagger.Application.Common.Interfaces;
using XMLAutoTagger.Application.Features.LegalPdf.DTOs;

namespace XMLAutoTagger.WebAPI.Pages.Legal
{
    public class JudgesModel : PageModel
    {
        private readonly ILegalWorkspaceService _workspace;
        public JudgesModel(ILegalWorkspaceService workspace) => _workspace = workspace;

        public JudgeWorkspaceResultDto Data { get; private set; } = null!;

        public IActionResult OnGet(int? id = null, string? judgeSearch = null, string status = "All", int page = 1)
        {
            if (status != "All" && !LegalCaseStatuses.All.Contains(status))
            {
                return BadRequest("Unsupported case status.");
            }

            var result = _workspace.GetJudges(id, judgeSearch, status, page);
            if (id.HasValue && result == null) return NotFound();
            Data = result!;
            return Page();
        }
    }
}
