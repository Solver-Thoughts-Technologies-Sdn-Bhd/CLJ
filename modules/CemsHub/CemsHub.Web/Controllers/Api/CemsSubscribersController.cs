using CemsHub.Application;
using CemsHub.Domain;
using Microsoft.AspNetCore.Mvc;

namespace CemsHub.Web.Controllers.Api;

[ApiController]
[Route("api/v1/cems")]
public class CemsSubscribersController(ISubscriberService service) : ControllerBase
{
    [HttpGet("dashboard-summary")]
    public async Task<IActionResult> Dashboard()
    {
        var dash = await service.GetDashboardAsync();
        return Ok(new
        {
            dash.Total,
            dash.Active,
            dash.NotActive,
            dash.Locked,
            dash.CleanCount,
            dash.QueueCount,
            dash.HealthPercent,
            dash.OptOutEvents,
            dash.OptedOutSubscribersCount,
            dash.GroupCounts,
            dash.OptOutCounts
        });
    }

    [HttpGet("subscribers")]
    public async Task<IActionResult> Search(
        [FromQuery] string? q = null,
        [FromQuery] string? status = null,
        [FromQuery] string? item = null,
        [FromQuery] int? limit = null)
    {
        UserStatus? st = Enum.TryParse<UserStatus>(status, true, out var s) ? s : null;
        SubscriptionItem? it = Enum.TryParse<SubscriptionItem>(item, true, out var i) ? i : null;
        var rows = await service.SearchAsync(q, st, it, limit);
        return Ok(rows.Select(x => new
        {
            id = x.Id,
            fullName = x.FullName,
            email = x.Email,
            organisation = x.Organisation,
            phone = x.Phone,
            status = x.Status.ToString(),
            statusLabel = x.Status.Text(),
            items = Enum.GetValues<SubscriptionItem>().ToDictionary(k => k.ToString(), k => x.State(k).ToString()),
            createdAt = x.CreatedAt,
            updatedAt = x.UpdatedAt
        }));
    }

    [HttpGet("subscribers/{id:guid}")]
    public async Task<IActionResult> GetById(Guid id)
    {
        var x = await service.FindAsync(id);
        if (x is null) return NotFound();
        return Ok(new
        {
            id = x.Id,
            fullName = x.FullName,
            email = x.Email,
            organisation = x.Organisation,
            phone = x.Phone,
            status = x.Status.ToString(),
            items = Enum.GetValues<SubscriptionItem>().ToDictionary(k => k.ToString(), k => x.State(k).ToString()),
            selected = Enum.GetValues<SubscriptionItem>().Where(k => x.State(k) == ItemState.Subscribed).Select(k => k.ToString()).ToList(),
            optedOut = Enum.GetValues<SubscriptionItem>().Where(k => x.State(k) == ItemState.OptedOut).Select(k => k.ToString()).ToList()
        });
    }

    [HttpPost("subscribers")]
    public async Task<IActionResult> Save([FromBody] SubscriberInput input)
    {
        if (!ModelState.IsValid)
            return BadRequest(new { errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).ToArray() });

        var errs = await service.SaveAsync(input);
        return errs.Count > 0 ? BadRequest(new { errors = errs.Values.ToArray(), fields = errs }) : Ok(new { success = true });
    }

    [HttpDelete("subscribers/{id:guid}")]
    public async Task<IActionResult> Remove(Guid id)
    {
        var ok = await service.RemoveAsync(id);
        return ok ? Ok(new { success = true }) : NotFound();
    }

    [HttpGet("cleaning")]
    public async Task<IActionResult> Cleaning()
    {
        var allTask = service.SearchAsync();
        var rulesTask = service.GetRulesAsync();
        await Task.WhenAll(allTask, rulesTask);
        var all = allTask.Result;
        var rules = rulesTask.Result;
        var queue = new List<CleaningItemDto>();
        foreach (var s in all)
        {
            var issue = EmailRules.Check(s.Email);
            string? problem = null;
            if (issue == Issue.Malformed) problem = "Malformed email";
            else if (issue == Issue.Disposable && rules.BlockDisposable) problem = "Disposable domain";
            else if (issue == Issue.RoleAccount && rules.HoldRoleAccounts && s.State(SubscriptionItem.OfficeUsers) != ItemState.Subscribed)
                problem = "Role account (not Office users)";
            else if (rules.BlockTypos && EmailRules.Suggest(s.Email) is { } fix)
                problem = $"Possible typo → {fix}";
            if (problem != null)
                queue.Add(new CleaningItemDto(s.Id, s.FullName, s.Email, s.Organisation, problem));
        }
        var total = all.Count;
        var cleanCount = Math.Max(0, total - queue.Count);
        var healthPercent = total == 0 ? 100 : (int)Math.Round(cleanCount * 100.0 / total);
        return Ok(new { total, cleanCount, healthPercent, queue, rules });
    }

    [HttpPut("rules")]
    public async Task<IActionResult> SaveRules([FromBody] RuleSettings rules)
    {
        await service.SaveRulesAsync(rules);
        return Ok(new { success = true });
    }

    public record OptOutRequest(Guid Id, string Scope);

    [HttpPost("opt-outs")]
    public async Task<IActionResult> RecordOptOut([FromBody] OptOutRequest req)
    {
        SubscriptionItem? item = string.Equals(req.Scope, "all", StringComparison.OrdinalIgnoreCase)
            ? null
            : Enum.TryParse<SubscriptionItem>(req.Scope, true, out var parsed) ? parsed : null;

        if (!string.Equals(req.Scope, "all", StringComparison.OrdinalIgnoreCase) && item is null)
            return BadRequest(new { errors = new[] { "Invalid opt-out scope." } });

        var ok = await service.OptOutAsync(req.Id, item, "Admin Console");
        return ok ? Ok(new { success = true }) : BadRequest(new { errors = new[] { "Subscriber not found or already opted out of that scope." } });
    }

    [HttpGet("opt-outs")]
    public async Task<IActionResult> GetOptOuts()
    {
        var summary = await service.GetOptOutSummaryAsync();
        return Ok(new { counts = summary.Counts, optedOutSubscribers = summary.OptedOutSubscribers, log = summary.Log });
    }
}
