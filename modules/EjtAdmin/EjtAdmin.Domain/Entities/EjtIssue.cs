using EjtAdmin.Domain.Enums;

namespace EjtAdmin.Domain.Entities;

public class EjtIssue
{
    // Issue metadata
    public int Id { get; set; }
    public long Revision { get; set; }
    public bool HasPdf { get; set; }
    public DateTime IssueDate { get; set; }
    public int Year { get; set; }
    public string IssueNo { get; set; } = "";
    public string IssueName { get; set; } = "";
    public string? Note { get; set; }
    public EjtStatus Status { get; set; } = EjtStatus.Draft;

    // Extracted judgment data
    public bool HasExtraction { get; set; }
    public string Citation { get; set; } = "";
    public string CaseStatus { get; set; } = "";
    public string Title { get; set; } = "";
    public string Court { get; set; } = "";
    public string Judges { get; set; } = "";
    public string CaseNumber { get; set; } = "";
    public string JudgmentDate { get; set; } = "";
    public string Subject { get; set; } = "";
    public string Headnotes { get; set; } = "";
    public string JudgmentHtml { get; set; } = "";   // UNTRUSTED: always sanitize before rendering

    // Uploaded file info (optional metadata)
    public string? OriginalFileName { get; set; }
    public byte[]? PdfBytes { get; set; }

    // Workflow metadata (local now; shared workflow engine later)
    public string? TemplateId { get; set; }
    public string? ReviewerComment { get; set; }
    public string? CreatedByName { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public EjtIssue Clone() => (EjtIssue)MemberwiseClone();
}
