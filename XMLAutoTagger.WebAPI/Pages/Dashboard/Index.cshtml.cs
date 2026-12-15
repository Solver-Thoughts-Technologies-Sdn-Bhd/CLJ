using System;
using System.Threading.Tasks;
using MediatR;
using Microsoft.AspNetCore.Mvc.RazorPages;
using XMLAutoTagger.Application.Common.Interfaces;
using XMLAutoTagger.Application.Features.LegislationRecords;
using XMLAutoTagger.Application.Features.LegislationRecords.Queries;

namespace XMLAutoTagger.WebAPI.Pages.Dashboard
{
    public class IndexModel : PageModel
    {
        private readonly IMediator _mediator;
        private readonly ICurrentUserService _currentUser;

        public IndexModel(IMediator mediator, ICurrentUserService currentUser)
        {
            _mediator = mediator;
            _currentUser = currentUser;
        }

        public UserDashboardDto Data { get; private set; } = null!;

        public async Task OnGetAsync()
        {
            var uid = _currentUser.UserId ?? Guid.Empty;
            var uname = _currentUser.Username ?? Request.Cookies["user_name"] ?? "User";
            var role = _currentUser.RoleCode ?? Request.Cookies["user_role"] ?? "viewer";
            bool canViewAll = string.Equals(role, "admin", StringComparison.OrdinalIgnoreCase)
                || string.Equals(role, "Administrator", StringComparison.OrdinalIgnoreCase)
                || string.Equals(role, "senior_editor", StringComparison.OrdinalIgnoreCase)
                || string.Equals(role, "Senior Editor", StringComparison.OrdinalIgnoreCase);

            Data = await _mediator.Send(new GetUserDashboardQuery(uid, uname, role, canViewAll));
        }
    }
}
