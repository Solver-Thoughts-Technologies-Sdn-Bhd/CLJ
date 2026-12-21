using EjtAdmin.Application.Common;
using EjtAdmin.Application.Common.Interfaces;
using EjtAdmin.Application.Features.EjtIssues;
using EjtAdmin.Domain.Entities;
using EjtAdmin.Domain.Enums;

namespace EjtAdmin.Infrastructure.Storage;

/// <summary>
/// Thread-safe in-memory store (no DB required yet). Swap for PgEjtIssueStore behind IEjtIssueStore later.
/// </summary>
public class InMemoryEjtIssueStore : IEjtIssueStore
{
    private readonly object _gate = new();
    private readonly List<EjtIssue> _issues;
    private readonly IEjtTemplateService _templates;
    private int _nextId;

    public InMemoryEjtIssueStore(IEjtTemplateService templates)
    {
        _templates = templates;
        _issues = SeedData.Create();
        _nextId = _issues.Max(i => i.Id) + 1;
    }

    internal static bool IsEditable(EjtIssue i) => i.Status is EjtStatus.New or EjtStatus.Draft;

    public Task<IReadOnlyList<EjtIssue>> GetAllAsync(EjtStatus? status = null, string? query = null, int? year = null)
    {
        lock (_gate)
        {
            IEnumerable<EjtIssue> q = _issues;
            if (status.HasValue) q = q.Where(i => i.Status == status.Value);
            if (year.HasValue) q = q.Where(i => i.Year == year.Value);
            if (!string.IsNullOrWhiteSpace(query))
            {
                var term = query.Trim();
                q = q.Where(i =>
                    i.IssueNo.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    i.IssueName.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    i.Citation.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    i.Title.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    i.Court.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    i.CaseNumber.Contains(term, StringComparison.OrdinalIgnoreCase));
            }
            return Task.FromResult<IReadOnlyList<EjtIssue>>(
                q.OrderByDescending(i => i.IssueDate).ThenByDescending(i => i.Id).Select(i => i.Clone()).ToList());
        }
    }

    public Task<EjtIssue?> GetByIdAsync(int id)
    {
        lock (_gate) return Task.FromResult(_issues.FirstOrDefault(i => i.Id == id)?.Clone());
    }

    public Task<ServiceResult<EjtIssue>> CreateAsync(CreateEjtRequest r, string? createdByName = null)
    {
        var errors = new List<string>();
        if (r.IssueDate is null || r.Year is null || string.IsNullOrWhiteSpace(r.IssueNo) || string.IsNullOrWhiteSpace(r.IssueName))
            return Task.FromResult(ServiceResult<EjtIssue>.Fail("All required fields must be supplied."));

        if (r.IssueDate.Value.Year != r.Year.Value)
            errors.Add($"e-JT Year ({r.Year}) must match the year of the e-JT Date ({r.IssueDate.Value.Year}).");

        lock (_gate)
        {
            if (_issues.Any(i => i.IssueNo.Equals(r.IssueNo.Trim(), StringComparison.OrdinalIgnoreCase)))
                errors.Add($"Issue No '{r.IssueNo}' already exists.");
            if (errors.Count > 0)
                return Task.FromResult(ServiceResult<EjtIssue>.Fail(errors.ToArray()));

            var now = DateTime.UtcNow;
            var issue = new EjtIssue
            {
                Id = _nextId++,
                IssueDate = r.IssueDate.Value.Date,
                Year = r.Year.Value,
                IssueNo = r.IssueNo.Trim(),
                IssueName = r.IssueName.Trim(),
                Note = r.Note?.Trim(),
                Status = EjtStatus.Draft,
                CreatedByName = string.IsNullOrWhiteSpace(createdByName) ? "User" : createdByName,
                CreatedAt = now,
                UpdatedAt = now
            };
            _issues.Add(issue);
            return Task.FromResult(ServiceResult<EjtIssue>.Ok(issue.Clone()));
        }
    }

    public Task<ServiceResult<EjtIssue>> SaveContentAsync(int id, ExtractedEjtData d, string? originalFileName = null, byte[]? pdfBytes = null)
    {
        lock (_gate)
        {
            var i = _issues.FirstOrDefault(x => x.Id == id);
            if (i is null) return Task.FromResult(ServiceResult<EjtIssue>.Fail("Issue not found."));
            if (!IsEditable(i)) return Task.FromResult(ServiceResult<EjtIssue>.Fail("This issue is locked and can no longer be edited."));
            if (!string.IsNullOrWhiteSpace(d.TemplateId) && _templates.Find(d.TemplateId) is null)
                return Task.FromResult(ServiceResult<EjtIssue>.Fail("Unknown template selected."));

            i.Citation = d.Citation;
            i.CaseStatus = d.CaseStatus;
            i.Title = d.Title;
            i.Court = d.Court;
            i.Judges = d.Judges;
            i.CaseNumber = d.CaseNumber;
            i.JudgmentDate = d.JudgmentDate;
            i.Subject = d.Subject;
            i.Headnotes = d.Headnotes;
            i.JudgmentHtml = d.JudgmentHtml;
            i.TemplateId = string.IsNullOrWhiteSpace(d.TemplateId) ? "standard" : d.TemplateId;
            i.HasExtraction = true;
            i.Status = EjtStatus.Draft;
            if (!string.IsNullOrWhiteSpace(originalFileName)) i.OriginalFileName = originalFileName;
            if (pdfBytes is { Length: > 0 }) i.PdfBytes = pdfBytes;
            i.UpdatedAt = DateTime.UtcNow;

            return Task.FromResult(ServiceResult<EjtIssue>.Ok(i.Clone()));
        }
    }

    public Task<ServiceResult<EjtIssue>> DeleteAsync(int id)
    {
        lock (_gate)
        {
            var i = _issues.FirstOrDefault(x => x.Id == id);
            if (i is null) return Task.FromResult(ServiceResult<EjtIssue>.Fail("Issue not found."));
            _issues.Remove(i);
            return Task.FromResult(ServiceResult<EjtIssue>.Ok(i.Clone()));
        }
    }

    internal Task<ServiceResult<EjtIssue>> MutateAsync(int id, Func<EjtIssue, ServiceResult> action)
    {
        lock (_gate)
        {
            var i = _issues.FirstOrDefault(x => x.Id == id);
            if (i is null) return Task.FromResult(ServiceResult<EjtIssue>.Fail("Issue not found."));
            var res = action(i);
            if (!res.Succeeded) return Task.FromResult(ServiceResult<EjtIssue>.Fail(res.Errors));
            i.UpdatedAt = DateTime.UtcNow;
            return Task.FromResult(ServiceResult<EjtIssue>.Ok(i.Clone()));
        }
    }
}
