using System.Text.Json.Serialization;

namespace CemsHub.Domain;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum UserStatus { Active, NotActive, Locked }
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum SubscriptionItem { Prime, Pulse, OfficeUsers, Subscribers }
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ItemState { NotSelected, Subscribed, OptedOut }
public enum Issue { None, Malformed, RoleAccount, Disposable }

public class Subscriber
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public bool IsDeleted { get; set; }
    public string FullName { get; set; } = "";
    public string Email { get; set; } = "";
    public string Organisation { get; set; } = "";
    public string Phone { get; set; } = "";
    public UserStatus Status { get; set; } = UserStatus.Active;
    public Dictionary<SubscriptionItem, ItemState> Items { get; set; } =
        Enum.GetValues<SubscriptionItem>().ToDictionary(i => i, _ => ItemState.NotSelected);
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public ItemState State(SubscriptionItem i) => Items.TryGetValue(i, out var st) ? st : ItemState.NotSelected;
}

public class Suppression
{
    public string Email { get; set; } = "";
    public string Item { get; set; } = "";
}

public class OptOutEntry
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public DateTime OccurredAt { get; set; } = DateTime.UtcNow;
    public string Email { get; set; } = "";
    public string Scope { get; set; } = "";
    public string Via { get; set; } = "";
}

public class RuleSettings
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string RuleKey { get; set; } = "default";
    public bool BlockDisposable { get; set; } = true;
    public bool HoldRoleAccounts { get; set; } = true;
    public bool BlockTypos { get; set; } = true;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public class ImportJob
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Owner { get; set; } = "";
    public string FileName { get; set; } = "";
    public string StoredPath { get; set; } = "";
    public int Imported { get; set; }
    public int Rejected { get; set; }
    public string Errors { get; set; } = "";
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
}

public class CemsAuditEntry
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public DateTime WhenUtc { get; set; } = DateTime.UtcNow;
    public string Actor { get; set; } = "";
    public string Action { get; set; } = "";
    public string Target { get; set; } = "";
}
