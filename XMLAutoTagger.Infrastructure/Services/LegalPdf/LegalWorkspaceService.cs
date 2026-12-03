using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using XMLAutoTagger.Application.Common.Interfaces;
using XMLAutoTagger.Application.Features.LegalPdf.DTOs;

namespace XMLAutoTagger.Infrastructure.Services.LegalPdf
{
    /// <summary>
    /// Immutable, synthetic demonstration workspace data for Legal case dashboard, search, judge directory, and calendar.
    /// </summary>
    public sealed class LegalWorkspaceService : ILegalWorkspaceService
    {
        public const int CurrentUserId = 1;

        public DateOnly Today { get; } =
            DateOnly.FromDateTime(DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(8)).DateTime);

        public IReadOnlyList<DirectoryJudgeDto> Judges { get; }
        public IReadOnlyList<WorkspaceCaseDto> Cases { get; }
        public IReadOnlyList<WorkspaceActivityDto> Activities { get; }
        public IReadOnlyList<WorkspaceDeadlineDto> Deadlines { get; }

        public static readonly string[] CitationTypes = ["CLJ", "AMR", "MLJ", "MLRA", "CLJU"];

        public IReadOnlyList<string> Jurisdictions { get; } =
        [
            "Court of Appeal",
            "High Court — Kuala Lumpur",
            "High Court — Shah Alam",
            "Sessions Court — Seremban",
            "Industrial Court"
        ];

        public LegalWorkspaceService()
        {
            Judges = new List<DirectoryJudgeDto>
            {
                new(1, "Aina Farhana", "High Court Judge", "AF"),
                new(2, "Daniel Wong", "Court of Appeal Judge", "DW"),
                new(3, "Nurul Huda", "Sessions Court Judge", "NH"),
                new(4, "Ravi Menon", "Industrial Court Chairman", "RM"),
                new(5, "Sofia Iskandar", "High Court Judge", "SI"),
                new(6, "Amir Hakim", "Court of Appeal Judge", "AH")
            }.AsReadOnly();

            var judgeLookup = Judges.ToDictionary(j => j.Id, j => j.Name);

            string[] plaintiffs =
            [
                "Meridian Holdings Sdn. Bhd.",
                "Nur Aisyah binti Hassan",
                "Crestview Development Sdn. Bhd.",
                "Pendakwa Raya",
                "Aruna Logistics Sdn. Bhd.",
                "Tan Wei Lin",
                "Bumi Sentosa Sdn. Bhd.",
                "Kamal bin Abdullah"
            ];

            string[] defendants =
            [
                "Puncak Ventures Sdn. Bhd.",
                "Sentral Assurance Berhad",
                "Lim Kok Seng",
                "Hafiz bin Rahman",
                "Northstar Trading Sdn. Bhd.",
                "Daya Resources Berhad",
                "Metro Capital Sdn. Bhd.",
                "Suria Industries Sdn. Bhd."
            ];

            var cases = new List<WorkspaceCaseDto>();
            for (var i = 1; i <= 78; i++)
            {
                var received = Today.AddDays(-((i * 17) % 640));
                var judgeId = (i - 1) % 6 + 1;
                var jurisdiction = Jurisdictions[judgeId switch
                {
                    1 => 1,
                    2 => 0,
                    3 => 3,
                    4 => 4,
                    5 => 2,
                    _ => 0
                }];

                cases.Add(new WorkspaceCaseDto(
                    i,
                    $"DEMO-WA-{(i % 3 == 0 ? "22NCVC" : "12B")}-{100 + i}-{received:MM/yyyy}",
                    [
                        new WorkspaceCasePartyDto(plaintiffs[(i - 1) % 8], "Plaintiff"),
                        new WorkspaceCasePartyDto(defendants[(i - 1) % 8], "Defendant")
                    ],
                    judgeId,
                    judgeLookup[judgeId],
                    jurisdiction,
                    received.Year,
                    received,
                    i % 4 == 2 || received.AddDays(12) > Today ? null : received.AddDays(12),
                    LegalCaseStatuses.All[(i - 1) % 4],
                    CitationTypes[(i - 1) % 5],
                    i % 3 == 0 ? 2 : 1,
                    i % 4 == 0 ? 2 : 1
                ));
            }
            Cases = cases.AsReadOnly();
            var caseLookup = Cases.ToDictionary(c => c.Id, c => c.CaseNumber);

            Activities = new List<WorkspaceActivityDto>
            {
                new(1, caseLookup[1], "Case status changed to Accepted CLJ", DateTimeOffset.UtcNow.AddMinutes(-18)),
                new(4, caseLookup[4], "New judgment document uploaded", DateTimeOffset.UtcNow.AddMinutes(-54)),
                new(7, caseLookup[7], "Case assigned to your workspace", DateTimeOffset.UtcNow.AddHours(-2)),
                new(12, caseLookup[12], "Citation review completed", DateTimeOffset.UtcNow.AddHours(-4)),
                new(15, caseLookup[15], "Case details updated", DateTimeOffset.UtcNow.AddHours(-7)),
                new(22, caseLookup[22], "New document ready for review", DateTimeOffset.UtcNow.AddDays(-1))
            }.AsReadOnly();

            Deadlines = new List<WorkspaceDeadlineDto>
            {
                new(3, caseLookup[3], "Complete citation review", Today, 1),
                new(7, caseLookup[7], "Review judgment metadata", Today.AddDays(1), 1),
                new(12, caseLookup[12], "Prepare publication handoff", Today.AddDays(2), 1),
                new(19, caseLookup[19], "Verify counsel details", Today.AddDays(4), 1),
                new(22, caseLookup[22], "Editorial review", Today.AddDays(6), 1),
                new(27, caseLookup[27], "Case quality check", Today.AddDays(10), 2)
            }.AsReadOnly();
        }

        public WorkspaceDashboardDto GetDashboard()
        {
            string Trend(IEnumerable<WorkspaceCaseDto> rows)
            {
                var list = rows.ToArray();
                var now = list.Count(c => c.ReceivedDate >= Today.AddDays(-29));
                var before = list.Count(c => c.ReceivedDate >= Today.AddDays(-59) && c.ReceivedDate < Today.AddDays(-29));
                return before == 0
                    ? (now == 0 ? "No change in the last 30 days" : $"{now} new · last 30 days")
                    : $"{(now - before) * 100.0 / before:+0;-0;0}% vs. prior 30 days";
            }

            var uploaded = Cases.Where(c => c.UploadedBy == CurrentUserId);
            var assigned = Cases.Where(c => c.AssignedTo == CurrentUserId);
            var progress = assigned.Where(c => c.Status == "In Progress");

            return new WorkspaceDashboardDto(
                uploaded.Count(),
                assigned.Count(),
                progress.Count(),
                Trend(uploaded),
                Trend(assigned),
                Trend(progress),
                CitationTypes.ToDictionary(t => t, t => Cases.Count(c => c.CitationType == t)),
                Activities,
                Deadlines.Where(d => d.AssignedTo == CurrentUserId && d.DueDate >= Today).OrderBy(d => d.DueDate).Take(5).ToArray(),
                Today);
        }

        public WorkspaceSearchResultDto SearchCases(CaseSearchQueryDto query)
        {
            query.PageSize = new[] { 10, 20, 50 }.Contains(query.PageSize) ? query.PageSize : 10;
            query.Page = Math.Max(1, query.Page);

            var all = Sort(Filter(query), query).ToArray();
            var pages = Math.Max(1, (int)Math.Ceiling(all.Length / (double)query.PageSize));
            query.Page = Math.Min(query.Page, pages);

            return new WorkspaceSearchResultDto(
                query,
                all.Skip((query.Page - 1) * query.PageSize).Take(query.PageSize).ToArray(),
                all.Length,
                pages,
                Judges,
                Jurisdictions);
        }

        public byte[] ExportCasesCsv(CaseSearchQueryDto query)
        {
            var sb = new StringBuilder("Case Number,Party Names,Judge Name,Jurisdiction,Year Received,Status\r\n");
            foreach (var c in Sort(Filter(query), query))
            {
                sb.AppendLine(string.Join(",",
                    new[]
                    {
                        c.CaseNumber,
                        c.PartyDisplay,
                        c.JudgeName,
                        c.Jurisdiction,
                        c.YearReceived.ToString(),
                        c.Status
                    }.Select(EscapeCsv)));
            }

            return Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
        }

        public CaseDetailsResultDto? GetCaseDetails(int id)
        {
            var item = Cases.FirstOrDefault(c => c.Id == id);
            if (item == null) return null;

            return new CaseDetailsResultDto(
                item,
                Judges.Single(j => j.Id == item.JudgeId),
                Activities.Where(a => a.CaseId == id).ToArray(),
                Deadlines.Where(d => d.CaseId == id).ToArray());
        }

        public JudgeWorkspaceResultDto? GetJudges(int? id, string? judgeSearch, string status = "All", int page = 1)
        {
            var judges = Judges
                .Where(j => string.IsNullOrWhiteSpace(judgeSearch) || j.Name.Contains(judgeSearch.Trim(), StringComparison.OrdinalIgnoreCase))
                .ToArray();

            var selected = id.HasValue ? Judges.FirstOrDefault(j => j.Id == id) : judges.FirstOrDefault();
            if (id.HasValue && selected == null) return null;

            var all = Cases.Where(c => c.JudgeId == selected?.Id).ToArray();
            var filtered = all
                .Where(c => status == "All" || c.Status == status)
                .OrderByDescending(c => c.ReceivedDate)
                .ToArray();

            var pages = Math.Max(1, (int)Math.Ceiling(filtered.Length / 8.0));
            page = Math.Clamp(page, 1, pages);

            return new JudgeWorkspaceResultDto(
                judges,
                selected,
                filtered.Skip((page - 1) * 8).Take(8).ToArray(),
                Judges.ToDictionary(j => j.Id, j => Cases.Count(c => c.JudgeId == j.Id)),
                all.Length,
                all.Count(c => c.Status == "In Progress"),
                judgeSearch,
                status,
                page,
                pages);
        }

        public CalendarWorkspaceResultDto GetCalendar(int? year, int? month)
        {
            var date = new DateOnly(year ?? Today.Year, month ?? Today.Month, 1);
            var deadlines = Deadlines
                .Where(d => d.AssignedTo == CurrentUserId && d.DueDate.Year == date.Year && d.DueDate.Month == date.Month)
                .ToArray();

            return new CalendarWorkspaceResultDto(date, deadlines);
        }

        private IEnumerable<WorkspaceCaseDto> Filter(CaseSearchQueryDto q)
        {
            IEnumerable<WorkspaceCaseDto> rows = Cases;
            static bool Has(string value, string? term) =>
                string.IsNullOrWhiteSpace(term) || value.Contains(term.Trim(), StringComparison.OrdinalIgnoreCase);

            rows = rows.Where(c =>
                Has(c.CaseNumber + " " + c.PartyDisplay + " " + c.JudgeName, q.Q) &&
                Has(c.CaseNumber, q.CaseNumber) &&
                Has(c.PartyDisplay, q.PartyName));

            if (q.JudgeId.HasValue) rows = rows.Where(c => c.JudgeId == q.JudgeId);
            if (q.Jurisdictions.Length > 0) rows = rows.Where(c => q.Jurisdictions.Contains(c.Jurisdiction));
            if (q.Statuses.Length > 0) rows = rows.Where(c => q.Statuses.Contains(c.Status));
            if (q.FromYear.HasValue) rows = rows.Where(c => c.YearReceived >= q.FromYear);
            if (q.ToYear.HasValue) rows = rows.Where(c => c.YearReceived <= q.ToYear);

            rows = q.Scope switch
            {
                "uploaded" => rows.Where(c => c.UploadedBy == CurrentUserId),
                "assigned" => rows.Where(c => c.AssignedTo == CurrentUserId),
                "progress" => rows.Where(c => c.AssignedTo == CurrentUserId && c.Status == "In Progress"),
                _ => rows
            };

            return rows;
        }

        private static IEnumerable<WorkspaceCaseDto> Sort(IEnumerable<WorkspaceCaseDto> rows, CaseSearchQueryDto q)
        {
            Func<WorkspaceCaseDto, object> key = q.Sort switch
            {
                "number" => c => c.CaseNumber,
                "parties" => c => c.PartyDisplay,
                "judge" => c => c.JudgeName,
                "jurisdiction" => c => c.Jurisdiction,
                "year" => c => c.YearReceived,
                "status" => c => c.Status,
                _ => c => c.ReceivedDate
            };

            return (q.Direction == "asc" ? rows.OrderBy(key) : rows.OrderByDescending(key)).ThenBy(c => c.Id);
        }

        private static string EscapeCsv(string value)
        {
            var trimmed = value.TrimStart();
            if (trimmed.StartsWith('=') || trimmed.StartsWith('+') || trimmed.StartsWith('-') ||
                trimmed.StartsWith('@') || value.StartsWith('\t') || value.StartsWith('\r'))
            {
                value = "'" + value;
            }
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }
    }
}
