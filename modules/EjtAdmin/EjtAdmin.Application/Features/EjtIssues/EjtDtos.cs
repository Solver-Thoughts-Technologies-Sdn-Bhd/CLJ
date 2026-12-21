using System.ComponentModel.DataAnnotations;
using EjtAdmin.Domain.Entities;

namespace EjtAdmin.Application.Features.EjtIssues;

public class CreateEjtRequest
{
    [Required(ErrorMessage = "e-JT Date is required.")]
    public DateTime? IssueDate { get; set; }

    [Required(ErrorMessage = "e-JT Year is required.")]
    [Range(2000, 2100, ErrorMessage = "Year must be between 2000 and 2100.")]
    public int? Year { get; set; }

    [Required(ErrorMessage = "e-JT Issue No is required.")]
    [StringLength(50)]
    [RegularExpression(@"^e-JT \d{1,3}/\d{4}$", ErrorMessage = "Format must look like: e-JT 16/2026")]
    public string? IssueNo { get; set; }

    [Required(ErrorMessage = "e-JT Issue Name is required.")]
    [StringLength(200)]
    public string? IssueName { get; set; }

    [Required(ErrorMessage = "e-JT Editor Note is required.")]
    [StringLength(1000, ErrorMessage = "Note must be 1000 characters or fewer.")]
    public string? Note { get; set; }
}

public class ExtractedEjtData
{
    [System.Text.Json.Serialization.JsonIgnore]
    public string[]? Warnings { get; set; }
    [System.Text.Json.Serialization.JsonIgnore]
    public string[]? SubjectSections { get; set; }
    public string Citation { get; set; } = "";
    public string CaseStatus { get; set; } = "Active";
    public string Title { get; set; } = "";
    public string Court { get; set; } = "";
    public string Judges { get; set; } = "";
    public string CaseNumber { get; set; } = "";
    public string JudgmentDate { get; set; } = "";
    public string Subject { get; set; } = "";
    public string Headnotes { get; set; } = "";
    public string JudgmentHtml { get; set; } = "";
    public string? TemplateId { get; set; } = "standard";
}

public record WebpageTemplate(string Id, string Name, string Description, string CssClass);

public record PdfLine(int Page, string Text, double X0, double X1, double ItalicRatio, double BoldRatio);

public class ExtractionResult
{
    public ExtractedEjtData Data { get; init; } = new();
    public List<string> SubjectSections { get; } = new();
    public List<string> Warnings { get; } = new();
}

public record EjtIssueSummaryDto(
    int Id,
    long Revision,
    DateTime IssueDate,
    int Year,
    string IssueNo,
    string IssueName,
    string Status,
    bool HasExtraction,
    string Citation,
    string Title,
    string Court,
    string? TemplateId,
    string? ReviewerComment,
    string? CreatedByName,
    DateTime UpdatedAt);

public record EjtIssueDetailDto(
    int Id,
    long Revision,
    DateTime IssueDate,
    int Year,
    string IssueNo,
    string IssueName,
    string? Note,
    string Status,
    bool HasExtraction,
    string Citation,
    string CaseStatus,
    string Title,
    string Court,
    string Judges,
    string CaseNumber,
    string JudgmentDate,
    string Subject,
    string Headnotes,
    string JudgmentHtml,
    string SanitizedSubject,
    string SanitizedHeadnotes,
    string SanitizedJudgmentHtml,
    string? OriginalFileName,
    bool HasPdf,
    string? TemplateId,
    string TemplateCssClass,
    string? ReviewerComment,
    string? CreatedByName,
    DateTime CreatedAt,
    DateTime UpdatedAt);

public record EjtStatusCountDto(string Status, int Count);

public record EjtDashboardSummaryDto(
    int Total,
    int Draft,
    int InReview,
    int Approved,
    IReadOnlyList<EjtStatusCountDto> ByStatus,
    IReadOnlyList<EjtIssueSummaryDto> Recent);

public static class EjtMappings
{
    public static EjtIssueSummaryDto ToSummary(this EjtIssue i) => new(
        i.Id, i.Revision, i.IssueDate, i.Year, i.IssueNo, i.IssueName, i.Status.ToString(),
        i.HasExtraction, i.Citation, i.Title, i.Court, i.TemplateId,
        i.ReviewerComment, i.CreatedByName, i.UpdatedAt);
}
