using EjtAdmin.Application.Common;
using EjtAdmin.Application.Common.Interfaces;
using EjtAdmin.Domain.Entities;
using EjtAdmin.Domain.Enums;
using EjtAdmin.Infrastructure.Storage;

namespace EjtAdmin.Infrastructure.Workflow;

/// <summary>
/// Simple local workflow adapter (Draft -> InReview -> Approved).
/// Swap behind IEjtWorkflowAdapter when the shared multi-project workflow engine is built later.
/// </summary>
public class LocalEjtWorkflowAdapter : IEjtWorkflowAdapter
{
    private readonly InMemoryEjtIssueStore _store;
    private readonly IEjtTemplateService _templates;

    public LocalEjtWorkflowAdapter(IEjtIssueStore store, IEjtTemplateService templates)
    {
        _store = store as InMemoryEjtIssueStore
            ?? throw new InvalidOperationException("LocalEjtWorkflowAdapter requires InMemoryEjtIssueStore.");
        _templates = templates;
    }

    public Task<ServiceResult<EjtIssue>> SubmitForReviewAsync(int id) => _store.MutateAsync(id, i =>
    {
        if (!InMemoryEjtIssueStore.IsEditable(i)) return ServiceResult.Fail("Only New/Draft issues can be submitted for review.");
        if (!i.HasExtraction) return ServiceResult.Fail("Upload and extract the PDF before submitting for review.");
        if (_templates.Find(i.TemplateId) is null) return ServiceResult.Fail("Assign a webpage template before submitting.");
        i.Status = EjtStatus.InReview;
        i.ReviewerComment = null;
        return ServiceResult.Ok();
    });

    public Task<ServiceResult<EjtIssue>> RequestChangesAsync(int id, string? comment) => _store.MutateAsync(id, i =>
    {
        if (i.Status != EjtStatus.InReview) return ServiceResult.Fail("Only issues currently in review can be sent back.");
        i.Status = EjtStatus.Draft;
        i.ReviewerComment = string.IsNullOrWhiteSpace(comment) ? "Changes requested by Team Leader." : comment.Trim();
        return ServiceResult.Ok();
    });

    public Task<ServiceResult<EjtIssue>> ApproveAsync(int id) => _store.MutateAsync(id, i =>
    {
        if (i.Status != EjtStatus.InReview) return ServiceResult.Fail("Only issues currently in review can be approved.");
        i.Status = EjtStatus.Approved;
        i.ReviewerComment = null;
        return ServiceResult.Ok();
    });
}
