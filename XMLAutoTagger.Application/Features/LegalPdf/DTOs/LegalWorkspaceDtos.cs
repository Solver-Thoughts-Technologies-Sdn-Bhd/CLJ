using System;
using System.Collections.Generic;

namespace XMLAutoTagger.Application.Features.LegalPdf.DTOs
{
    public static class LegalCaseStatuses
    {
        public static readonly string[] All = ["CLJU", "Accepted CLJ", "In Progress", "Others"];

        public static string BadgeClass(string status) => status switch
        {
            "CLJU" => "b-w",
            "Accepted CLJ" => "b-s",
            "In Progress" => "b-a",
            _ => "b-n"
        };
    }

    public record DirectoryJudgeDto(int Id, string Name, string Title, string Initials);

    public record WorkspaceCasePartyDto(string Name, string Role);

    public record WorkspaceCaseDto(
        int Id,
        string CaseNumber,
        List<WorkspaceCasePartyDto> Parties,
        int JudgeId,
        string JudgeName,
        string Jurisdiction,
        int YearReceived,
        DateOnly ReceivedDate,
        DateOnly? JudgementDate,
        string Status,
        string CitationType,
        int UploadedBy,
        int AssignedTo)
    {
        public string PartyDisplay =>
            string.Join(" & ", Parties.FindAll(p => p.Role == "Plaintiff").ConvertAll(p => p.Name))
            + " vs. "
            + string.Join(" & ", Parties.FindAll(p => p.Role == "Defendant").ConvertAll(p => p.Name));
    }

    public record WorkspaceActivityDto(int CaseId, string CaseNumber, string Message, DateTimeOffset At);

    public record WorkspaceDeadlineDto(int CaseId, string CaseNumber, string Title, DateOnly DueDate, int AssignedTo);

    public class CaseSearchQueryDto
    {
        public string? Q { get; set; }
        public int? JudgeId { get; set; }
        public string? CaseNumber { get; set; }
        public string? PartyName { get; set; }
        public string[] Jurisdictions { get; set; } = [];
        public int? FromYear { get; set; }
        public int? ToYear { get; set; }
        public string[] Statuses { get; set; } = [];
        public string? Scope { get; set; }
        public string Sort { get; set; } = "received";
        public string Direction { get; set; } = "desc";
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 10;
    }

    public record WorkspaceSearchResultDto(
        CaseSearchQueryDto Query,
        IReadOnlyList<WorkspaceCaseDto> Cases,
        int Total,
        int PageCount,
        IReadOnlyList<DirectoryJudgeDto> Judges,
        IReadOnlyList<string> Jurisdictions);

    public record JudgeWorkspaceResultDto(
        IReadOnlyList<DirectoryJudgeDto> Judges,
        DirectoryJudgeDto? Selected,
        IReadOnlyList<WorkspaceCaseDto> Cases,
        IReadOnlyDictionary<int, int> Counts,
        int Total,
        int Active,
        string? Search,
        string Status,
        int Page,
        int PageCount);

    public record WorkspaceDashboardDto(
        int Uploaded,
        int Assigned,
        int InProgress,
        string UploadedTrend,
        string AssignedTrend,
        string ProgressTrend,
        IReadOnlyDictionary<string, int> Citations,
        IReadOnlyList<WorkspaceActivityDto> Activities,
        IReadOnlyList<WorkspaceDeadlineDto> Deadlines,
        DateOnly Today);

    public record CaseDetailsResultDto(
        WorkspaceCaseDto Case,
        DirectoryJudgeDto Judge,
        IReadOnlyList<WorkspaceActivityDto> Activities,
        IReadOnlyList<WorkspaceDeadlineDto> Deadlines);

    public record CalendarWorkspaceResultDto(
        DateOnly Month,
        IReadOnlyList<WorkspaceDeadlineDto> Deadlines);
}
