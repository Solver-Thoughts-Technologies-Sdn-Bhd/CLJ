using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;
using CemsHub.Domain;

namespace CemsHub.Application;

public static class Labels
{
    public static string Text(this SubscriptionItem i) => i == SubscriptionItem.OfficeUsers ? "Office users" : i.ToString();
    public static string Text(this UserStatus s) => s == UserStatus.NotActive ? "Not active" : s.ToString();
}

public static class EmailRules
{
    private static readonly string[] Roles = ["info", "admin", "sales", "support", "noreply"];
    private static readonly string[] Disposable = ["mailinator.com", "tempmail.com", "yopmail.com"];
    private static readonly Dictionary<string, string> Typos = new()
    {
        ["gmial.com"] = "gmail.com",
        ["gamil.com"] = "gmail.com",
        ["yaho.com"] = "yahoo.com",
        ["hotmial.com"] = "hotmail.com"
    };

    public static bool IsValid(string e) =>
        e.Length <= 254 && !e.Contains("..") &&
        Regex.IsMatch(e, @"^[A-Za-z0-9._%+\-]+@[A-Za-z0-9\-]+(\.[A-Za-z0-9\-]+)*\.[A-Za-z]{2,}$");

    public static Issue Check(string e)
    {
        if (!IsValid(e)) return Issue.Malformed;
        var p = e.ToLowerInvariant().Split('@');
        if (Disposable.Contains(p[1])) return Issue.Disposable;
        return Roles.Contains(p[0]) ? Issue.RoleAccount : Issue.None;
    }

    public static string? Suggest(string e)
    {
        var p = e.Split('@');
        return p.Length == 2 && Typos.TryGetValue(p[1].ToLowerInvariant(), out var d) ? $"{p[0]}@{d}" : null;
    }
}

public class SubscriberInput
{
    public Guid? Id { get; set; }

    [Required(ErrorMessage = "Enter the full name.")]
    [StringLength(100, MinimumLength = 2, ErrorMessage = "Use 2 to 100 characters.")]
    [RegularExpression(@"^\p{L}[\p{L} .'/@\-]+$", ErrorMessage = "Use letters, spaces and . ' / @ - only.")]
    public string FullName { get; set; } = "";

    [Required(ErrorMessage = "Enter the email address.")]
    [StringLength(254)]
    public string Email { get; set; } = "";

    [StringLength(120, ErrorMessage = "Use 120 characters or fewer.")]
    public string? Organisation { get; set; }

    [Required(ErrorMessage = "Enter the contact number.")]
    [RegularExpression(@"^(\+?60|0)\d{1,2}[\- ]?\d{3,4}[\- ]?\d{4}$", ErrorMessage = "Use a Malaysian number, e.g. 012-345 6789.")]
    public string Phone { get; set; } = "";

    [EnumDataType(typeof(UserStatus))]
    public UserStatus Status { get; set; } = UserStatus.Active;

    public List<SubscriptionItem> Selected { get; set; } = [];
}

public record CleaningItemDto(Guid Id, string FullName, string Email, string Organisation, string Problem);
public record CemsDashboardDto(
    int Total,
    int Active,
    int NotActive,
    int Locked,
    int CleanCount,
    int QueueCount,
    int HealthPercent,
    int OptOutEvents,
    int OptedOutSubscribersCount,
    Dictionary<string, int> GroupCounts,
    Dictionary<string, int> OptOutCounts);

public record OptOutSummaryDto(
    Dictionary<string, int> Counts,
    List<OptOutSubscriberDto> OptedOutSubscribers,
    IReadOnlyList<OptOutEntry> Log);

public record OptOutSubscriberDto(
    Guid Id,
    string FullName,
    string Email,
    string Organisation,
    string Status,
    List<string> OptedOutGroups);

public interface ICemsCurrentUser
{
    string Name { get; }
}

public interface ICemsData
{
    Task<List<Subscriber>> GetSubscribersAsync(string? query = null, UserStatus? status = null, SubscriptionItem? item = null, int? limit = null);
    Task<List<Subscriber>> GetOptedOutSubscribersAsync();
    Task<int> GetOptOutEventCountAsync();
    Task<bool> EmailExistsAsync(string email, Guid excludeId);
    Task<Subscriber?> GetSubscriberAsync(Guid id);
    Task UpsertSubscriberAsync(Subscriber s, bool isNew);
    Task<HashSet<SubscriptionItem>> GetSuppressedAsync(string email);
    Task AddSuppressionsAsync(string email, IEnumerable<SubscriptionItem> items);
    Task<List<OptOutEntry>> GetOptOutsAsync();
    Task AddOptOutAsync(OptOutEntry e);
    Task AddAuditAsync(CemsAuditEntry e);
    Task<RuleSettings> GetRulesAsync();
    Task SaveRulesAsync(RuleSettings rules);
    Task<ImportJob?> GetImportJobAsync(Guid id);
    Task<bool> HasImportedAsync();
    Task AddImportJobAsync(ImportJob job);
    Task SeedIfEmptyAsync(IEnumerable<Subscriber> seedRows);
}

public interface ISubscriberService
{
    Task<IReadOnlyList<Subscriber>> SearchAsync(string? query = null, UserStatus? status = null, SubscriptionItem? item = null, int? limit = null);
    Task<OptOutSummaryDto> GetOptOutSummaryAsync();
    Task<Subscriber?> FindAsync(Guid id);
    Task<Dictionary<string, string>> SaveAsync(SubscriberInput input);
    Task<bool> OptOutAsync(Guid id, SubscriptionItem? item, string via);
    Task<bool> RemoveAsync(Guid id);
    Task<RuleSettings> GetRulesAsync();
    Task SaveRulesAsync(RuleSettings rules);
    Task<IReadOnlyList<OptOutEntry>> GetOptOutLogAsync();
    Task<IReadOnlyList<CleaningItemDto>> GetCleaningQueueAsync();
    Task<CemsDashboardDto> GetDashboardAsync();
}
