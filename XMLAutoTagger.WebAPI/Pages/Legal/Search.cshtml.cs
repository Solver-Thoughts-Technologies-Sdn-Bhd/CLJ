using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using XMLAutoTagger.Application.Common.Interfaces;
using XMLAutoTagger.Application.Features.LegalPdf.DTOs;

namespace XMLAutoTagger.WebAPI.Pages.Legal
{
    public class SearchModel : PageModel
    {
        private readonly ILegalWorkspaceService _workspace;
        public SearchModel(ILegalWorkspaceService workspace) => _workspace = workspace;

        [BindProperty(SupportsGet = true)]
        public CaseSearchQueryDto Query { get; set; } = new();

        public WorkspaceSearchResultDto Result { get; private set; } = null!;

        public void OnGet()
        {
            if (Query.FromYear.HasValue && Query.ToYear.HasValue && Query.FromYear > Query.ToYear)
            {
                ModelState.AddModelError(string.Empty, "From year must not be later than To year.");
            }
            Result = _workspace.SearchCases(Query);
        }
    }
}
