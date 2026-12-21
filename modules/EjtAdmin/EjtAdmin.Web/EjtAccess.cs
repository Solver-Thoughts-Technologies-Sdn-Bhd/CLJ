using EjtAdmin.Infrastructure.Storage;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using XMLAutoTagger.Application.Common.Interfaces;

namespace EjtAdmin.Web;

public sealed class EjtAccess(ICurrentUserService user, IPermissionService permissions, EjtOperation op)
    : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var request = context.HttpContext.Request;
        var action = context.RouteData.Values["action"]?.ToString();
        var screen = action switch
        {
            "Approve" or "RequestChanges" => "ejt_approvals",
            "GetDashboardSummary" => "ejt_dashboard",
            "Queue" or "Deliveries" => "ejt_email_blast",
            _ => "ejt_issues"
        };
        var read = request.Method == "GET" || action == "Preview";
        if (user.UserId is not Guid id || id == Guid.Empty)
        {
            context.Result = new UnauthorizedResult();
            return;
        }
        var allowed = read ? await permissions.CanCurrentUserViewScreenAsync(screen)
                           : await permissions.CanCurrentUserEditScreenAsync(screen);
        if (!allowed && action is "Search" or "GetById")
            allowed = await permissions.CanCurrentUserViewScreenAsync("ejt_approvals");
        if (!allowed && action == "Search" && request.Query["status"] == "Approved")
            allowed = await permissions.CanCurrentUserViewScreenAsync("ejt_email_blast");
        if (!allowed)
        {
            context.Result = new ObjectResult(new { errors = new[] { "Missing permission for this e-JT action." } }) { StatusCode = 403 };
            return;
        }
        op.Actor = id;
        if (!read && context.RouteData.Values.ContainsKey("id"))
        {
            if (!long.TryParse(request.Headers["X-Ejt-Revision"], out var revision) || revision < 1)
            {
                context.Result = new BadRequestObjectResult(new { errors = new[] { "Refresh the issue before saving." } });
                return;
            }
            op.Revision = revision;
        }
        await next();
    }
}
