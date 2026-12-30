using CemsHub.Domain;

namespace CemsHub.Application;

public class SubscriberService(ICemsData data, ICemsCurrentUser user) : ISubscriberService
{
    public async Task<IReadOnlyList<Subscriber>> SearchAsync(string? query = null, UserStatus? status = null, SubscriptionItem? item = null, int? limit = null) =>
        await data.GetSubscribersAsync(query, status, item, limit);

    public Task<Subscriber?> FindAsync(Guid id) => data.GetSubscriberAsync(id);

    public Task<RuleSettings> GetRulesAsync() => data.GetRulesAsync();

    public async Task<IReadOnlyList<OptOutEntry>> GetOptOutLogAsync() => await data.GetOptOutsAsync();

    public async Task<Dictionary<string, string>> SaveAsync(SubscriberInput x)
    {
        var errors = new Dictionary<string, string>();
        var email = (x.Email ?? "").Trim().ToLowerInvariant();
        var isNew = !x.Id.HasValue || x.Id.Value == Guid.Empty;
        var current = isNew ? null : await data.GetSubscriberAsync(x.Id!.Value);
        var rules = await data.GetRulesAsync();
        var emailExists = await data.EmailExistsAsync(email, current?.Id ?? Guid.Empty);

        if (!isNew && current is null)
            errors[""] = "This subscriber no longer exists.";

        var issue = EmailRules.Check(email);
        if (issue == Issue.Malformed) errors["Email"] = "Enter a valid email, e.g. name@example.com.";
        else if (issue == Issue.Disposable && rules.BlockDisposable) errors["Email"] = "Temporary mailbox domains are not accepted.";
        else if (issue == Issue.RoleAccount && rules.HoldRoleAccounts && !x.Selected.Contains(SubscriptionItem.OfficeUsers))
            errors["Email"] = "Role accounts are allowed for Office users only.";
        else if (rules.BlockTypos && EmailRules.Suggest(email) is { } fix) errors["Email"] = $"Did you mean {fix}?";
        else if (emailExists)
            errors["Email"] = "This email is already in the database.";

        var blocked = await data.GetSuppressedAsync(email);
        var keptOut = Enum.GetValues<SubscriptionItem>()
            .Where(i => current?.State(i) == ItemState.OptedOut || blocked.Contains(i))
            .ToHashSet();

        if (!x.Selected.Any(i => !keptOut.Contains(i)) && keptOut.Count == 0)
            errors["Selected"] = "Choose at least one subscription item.";
        if (current is null && x.Selected.Any(keptOut.Contains))
            errors["Selected"] = "This email opted out of a chosen item. Untick it to continue.";

        if (errors.Count > 0) return errors;

        var target = current ?? new Subscriber { Id = Guid.NewGuid(), CreatedAt = DateTime.UtcNow };
        target.FullName = x.FullName.Trim();
        target.Email = email;
        target.Organisation = x.Organisation?.Trim() ?? "";
        target.Phone = x.Phone.Trim();
        target.Status = x.Status;
        target.UpdatedAt = DateTime.UtcNow;

        foreach (var i in Enum.GetValues<SubscriptionItem>())
            target.Items[i] = keptOut.Contains(i) ? ItemState.OptedOut
                : x.Selected.Contains(i) ? ItemState.Subscribed
                : ItemState.NotSelected;

        await data.UpsertSubscriberAsync(target, current is null);
        await data.AddSuppressionsAsync(target.Email, target.Items.Where(kv => kv.Value == ItemState.OptedOut).Select(kv => kv.Key));
        await data.AddAuditAsync(new CemsAuditEntry { Actor = user.Name, Action = current is null ? "create" : "update", Target = email });
        return errors;
    }

    public async Task<bool> OptOutAsync(Guid id, SubscriptionItem? item, string via)
    {
        var s = await data.GetSubscriberAsync(id);
        if (s is null) return false;

        var targets = item is { } one ? new[] { one } : Enum.GetValues<SubscriptionItem>();
        if (targets.All(i => s.State(i) == ItemState.OptedOut)) return false;

        foreach (var i in targets) s.Items[i] = ItemState.OptedOut;
        s.UpdatedAt = DateTime.UtcNow;

        await data.UpsertSubscriberAsync(s, false);
        await data.AddSuppressionsAsync(s.Email, targets);
        await data.AddOptOutAsync(new OptOutEntry
        {
            OccurredAt = DateTime.UtcNow,
            Email = s.Email,
            Scope = item?.Text() ?? "Everything",
            Via = via
        });
        await data.AddAuditAsync(new CemsAuditEntry { Actor = user.Name, Action = "opt-out", Target = s.Email });
        return true;
    }

    public async Task<bool> RemoveAsync(Guid id)
    {
        var s = await data.GetSubscriberAsync(id);
        if (s is null) return false;
        s.IsDeleted = true;
        s.UpdatedAt = DateTime.UtcNow;
        await data.UpsertSubscriberAsync(s, false);
        await data.AddAuditAsync(new CemsAuditEntry { Actor = user.Name, Action = "delete", Target = s.Email });
        return true;
    }

    public async Task SaveRulesAsync(RuleSettings rules)
    {
        await data.SaveRulesAsync(rules);
        await data.AddAuditAsync(new CemsAuditEntry { Actor = user.Name, Action = "rules", Target = "validation" });
    }

    public async Task<IReadOnlyList<CleaningItemDto>> GetCleaningQueueAsync()
    {
        var all = await data.GetSubscribersAsync();
        var rules = await data.GetRulesAsync();
        return BuildCleaningQueue(all, rules);
    }

    private static List<CleaningItemDto> BuildCleaningQueue(IReadOnlyList<Subscriber> all, RuleSettings rules)
    {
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
        return queue;
    }

    public async Task<OptOutSummaryDto> GetOptOutSummaryAsync()
    {
        var optUsersTask = data.GetOptedOutSubscribersAsync();
        var logTask = data.GetOptOutsAsync();
        await Task.WhenAll(optUsersTask, logTask);

        var optUsers = optUsersTask.Result;
        var counts = Enum.GetValues<SubscriptionItem>()
            .ToDictionary(i => i.Text(), i => optUsers.Count(s => s.State(i) == ItemState.OptedOut));

        var list = optUsers.Select(s => new OptOutSubscriberDto(
            s.Id,
            s.FullName,
            s.Email,
            s.Organisation,
            s.Status.Text(),
            Enum.GetValues<SubscriptionItem>()
                .Where(i => s.State(i) == ItemState.OptedOut)
                .Select(i => i.Text())
                .ToList()
        )).ToList();

        return new OptOutSummaryDto(counts, list, logTask.Result);
    }

    public async Task<CemsDashboardDto> GetDashboardAsync()
    {
        var allTask = data.GetSubscribersAsync();
        var rulesTask = data.GetRulesAsync();
        var optCountTask = data.GetOptOutEventCountAsync();
        await Task.WhenAll(allTask, rulesTask, optCountTask);

        var all = allTask.Result;
        var rules = rulesTask.Result;
        var queueCount = BuildCleaningQueue(all, rules).Count;
        var total = all.Count;
        var clean = Math.Max(0, total - queueCount);
        var health = total == 0 ? 100 : (int)Math.Round(clean * 100.0 / total);

        var groupCounts = Enum.GetValues<SubscriptionItem>()
            .ToDictionary(i => i.Text(), i => 0);
        var optOutCounts = Enum.GetValues<SubscriptionItem>()
            .ToDictionary(i => i.Text(), i => 0);

        int active = 0, notActive = 0, locked = 0, optedOutUsers = 0;
        var items = Enum.GetValues<SubscriptionItem>();
        foreach (var s in all)
        {
            if (s.Status == UserStatus.Active) active++;
            else if (s.Status == UserStatus.NotActive) notActive++;
            else if (s.Status == UserStatus.Locked) locked++;

            bool anyOptOut = false;
            foreach (var i in items)
            {
                var st = s.State(i);
                var key = i.Text();
                if (st == ItemState.Subscribed) groupCounts[key]++;
                else if (st == ItemState.OptedOut) { optOutCounts[key]++; anyOptOut = true; }
            }
            if (anyOptOut) optedOutUsers++;
        }

        return new CemsDashboardDto(
            total,
            active,
            notActive,
            locked,
            clean,
            queueCount,
            health,
            optCountTask.Result,
            optedOutUsers,
            groupCounts,
            optOutCounts);
    }
}
