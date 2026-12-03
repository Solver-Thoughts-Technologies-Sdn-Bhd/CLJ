using Microsoft.AspNetCore.Mvc.RazorPages;
using XMLAutoTagger.Application.Common.Interfaces;
using XMLAutoTagger.Application.Features.LegalPdf.DTOs;

namespace XMLAutoTagger.WebAPI.Pages.Legal
{
    public class DashboardModel : PageModel
    {
        private readonly ILegalWorkspaceService _workspace;
        public DashboardModel(ILegalWorkspaceService workspace) => _workspace = workspace;
        public WorkspaceDashboardDto Data { get; private set; } = null!;
        public void OnGet() => Data = _workspace.GetDashboard();
    }
}
