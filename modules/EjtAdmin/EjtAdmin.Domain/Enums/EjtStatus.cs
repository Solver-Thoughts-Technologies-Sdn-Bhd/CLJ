namespace EjtAdmin.Domain.Enums;

/// <summary>Lifecycle of an e-JT issue: New/Draft -> InReview -> Approved (locked).</summary>
public enum EjtStatus
{
    New,
    Draft,
    InReview,
    Approved
}
