using EjtAdmin.Domain.Entities;
using EjtAdmin.Domain.Enums;

namespace EjtAdmin.Infrastructure.Storage;

internal static class SeedData
{
    private const string SampleJudgment =
        "<h4>JUDGMENT</h4><p>This appeal concerns the scope of the statutory duties of the Bar Council.</p>" +
        "<ol><li>The first issue is whether the respondents had standing.</li><li>The second issue concerns the proper construction of the Act.</li></ol>" +
        "<blockquote>The Constitution is the supreme law of the Federation.</blockquote>";

    // SECURITY TEST PAYLOAD: verifies AllowListHtmlSanitizer neutralizes script, event handlers, and javascript: links.
    private const string XssJudgment =
        "<p>Legitimate paragraph with <b>bold</b> text.</p>" +
        "<script>alert('XSS 1')</script>" +
        "<img src=x onerror=\"alert('XSS 2')\">" +
        "<p onclick=\"alert('XSS 3')\">Paragraph with an inline handler.</p>" +
        "<a href=\"javascript:alert('XSS 4')\">Evil link</a> and <a href=\"https://www.example.com\">a safe link</a>.";

    private static EjtIssue Make(int id, string no, string name, DateTime date, EjtStatus status,
        bool extracted = true, string? judgment = null, string? template = "standard", string? comment = null) => new()
    {
        Id = id,
        IssueNo = no,
        IssueName = name,
        IssueDate = date,
        Year = date.Year,
        Status = status,
        Note = $"Sample note for {no}.",
        HasExtraction = extracted,
        Citation = extracted ? name : "",
        CaseStatus = extracted ? "Active" : "",
        Title = extracted ? $"SAMPLE PARTY {id} SDN BHD v. SAMPLE RESPONDENT {id}" : "",
        Court = extracted ? "COURT OF APPEAL, PUTRAJAYA" : "",
        Judges = extracted ? "CHOO KAH SING JCA\nFAIZAH JAMALUDIN JCA\nLIM HOCK LENG JCA" : "",
        CaseNumber = extracted ? $"[CIVIL APPEAL NO: W-02(NCvC)(W)-{100 + id}-03-2026]" : "",
        JudgmentDate = extracted ? date.AddDays(-14).ToString("dd MMMM yyyy").ToUpperInvariant() : "",
        Subject = extracted ? "<p>Abstract – Sample abstract paragraph.</p><p><strong>CONTRACT LAW:</strong> Sample subject paragraph.</p>" : "",
        Headnotes = extracted ? "Headnotes summarising the point of law decided by the Court." : "",
        JudgmentHtml = extracted ? (judgment ?? SampleJudgment) : "",
        TemplateId = extracted ? template : null,
        ReviewerComment = comment,
        CreatedByName = "System Seed",
        CreatedAt = date.ToUniversalTime(),
        UpdatedAt = date.ToUniversalTime()
    };

    public static List<EjtIssue> Create() => new()
    {
        Make(1, "e-JT 14/2025", "[2025] CLJ JT (14)", new DateTime(2025, 12, 18), EjtStatus.Approved),
        Make(2, "e-JT 09/2026", "[2026] CLJ JT (9)",  new DateTime(2026, 9, 24),  EjtStatus.Approved, template: "compact"),
        Make(3, "e-JT 10/2026", "[2026] CLJ JT (10)", new DateTime(2026, 10, 8),  EjtStatus.Approved, template: "modern"),
        Make(4, "e-JT 11/2026", "[2026] CLJ JT (11)", new DateTime(2026, 10, 22), EjtStatus.InReview),
        Make(5, "e-JT 12/2026", "[2026] CLJ JT (12)", new DateTime(2026, 11, 5),  EjtStatus.InReview, judgment: XssJudgment, template: "modern"),
        Make(6, "e-JT 13/2026", "[2026] CLJ JT (13)", new DateTime(2026, 11, 12), EjtStatus.Draft,
            comment: "Please correct the headnotes: the second paragraph is incomplete."),
        Make(7, "e-JT 15/2026", "[2026] CLJ JT (15)", new DateTime(2026, 11, 19), EjtStatus.Draft, extracted: false),
        Make(8, "e-JT 17/2026", "[2026] CLJ JT (17)", new DateTime(2026, 12, 3),  EjtStatus.New, extracted: false)
    };
}
