using XMLAutoTagger.Application.Features.LegalPdf.DTOs;

namespace XMLAutoTagger.Application.Common.Interfaces
{
    public interface ILegalWorkspaceService
    {
        WorkspaceDashboardDto GetDashboard();
        WorkspaceSearchResultDto SearchCases(CaseSearchQueryDto query);
        byte[] ExportCasesCsv(CaseSearchQueryDto query);
        CaseDetailsResultDto? GetCaseDetails(int id);
        JudgeWorkspaceResultDto? GetJudges(int? id, string? judgeSearch, string status = "All", int page = 1);
        CalendarWorkspaceResultDto GetCalendar(int? year, int? month);
    }
}
