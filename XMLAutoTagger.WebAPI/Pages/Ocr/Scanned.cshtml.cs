using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using XMLAutoTagger.Application.Common.Interfaces;

namespace XMLAutoTagger.WebAPI.Pages.Ocr
{
    public class ScannedModel : PageModel
    {
        private readonly IPermissionService _permissionService;
        private readonly ICurrentUserService _currentUserService;

        public ScannedModel(IPermissionService permissionService, ICurrentUserService currentUserService)
        {
            _permissionService = permissionService;
            _currentUserService = currentUserService;
        }

        public bool CanEdit { get; set; }

        public async Task<IActionResult> OnGetAsync()
        {
            bool hasSession = _currentUserService.IsAuthenticated || !string.IsNullOrEmpty(Request.Cookies["jwt_token"]);
            if (!hasSession)
            {
                return Redirect("/login");
            }

            if (!await _permissionService.CanCurrentUserViewScreenAsync("ocr_scanned"))
            {
                return Forbid();
            }

            CanEdit = await _permissionService.CanCurrentUserEditScreenAsync("ocr_scanned");
            return Page();
        }
    }
}
