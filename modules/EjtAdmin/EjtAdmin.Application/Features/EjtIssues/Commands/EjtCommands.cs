using EjtAdmin.Application.Common;
using EjtAdmin.Application.Common.Interfaces;
using MediatR;

namespace EjtAdmin.Application.Features.EjtIssues.Commands;

public record CreateEjtIssueCommand(CreateEjtRequest Request, string? CreatedByName = null) : IRequest<ServiceResult<EjtIssueSummaryDto>>;

public class CreateEjtIssueHandler : IRequestHandler<CreateEjtIssueCommand, ServiceResult<EjtIssueSummaryDto>>
{
    private readonly IEjtIssueStore _store;
    public CreateEjtIssueHandler(IEjtIssueStore store) => _store = store;

    public async Task<ServiceResult<EjtIssueSummaryDto>> Handle(CreateEjtIssueCommand cmd, CancellationToken ct)
    {
        var res = await _store.CreateAsync(cmd.Request, cmd.CreatedByName);
        return res.Succeeded && res.Value != null
            ? ServiceResult<EjtIssueSummaryDto>.Ok(res.Value.ToSummary())
            : ServiceResult<EjtIssueSummaryDto>.Fail(res.Errors);
    }
}

public record SaveEjtContentCommand(int Id, ExtractedEjtData Data, string? OriginalFileName = null, byte[]? PdfBytes = null) : IRequest<ServiceResult<EjtIssueSummaryDto>>;

public class SaveEjtContentHandler : IRequestHandler<SaveEjtContentCommand, ServiceResult<EjtIssueSummaryDto>>
{
    private readonly IEjtIssueStore _store;
    public SaveEjtContentHandler(IEjtIssueStore store) => _store = store;

    public async Task<ServiceResult<EjtIssueSummaryDto>> Handle(SaveEjtContentCommand cmd, CancellationToken ct)
    {
        var res = await _store.SaveContentAsync(cmd.Id, cmd.Data, cmd.OriginalFileName, cmd.PdfBytes);
        return res.Succeeded && res.Value != null
            ? ServiceResult<EjtIssueSummaryDto>.Ok(res.Value.ToSummary())
            : ServiceResult<EjtIssueSummaryDto>.Fail(res.Errors);
    }
}

public record ExtractEjtPdfCommand(int Id, byte[] PdfBytes, string FileName) : IRequest<ServiceResult<ExtractionResult>>;

public class ExtractEjtPdfHandler : IRequestHandler<ExtractEjtPdfCommand, ServiceResult<ExtractionResult>>
{
    private readonly IEjtIssueStore _store;
    private readonly IEjtPdfExtractionService _extractor;
    private readonly IEjtHtmlSanitizer _sanitizer;

    public ExtractEjtPdfHandler(IEjtIssueStore store, IEjtPdfExtractionService extractor, IEjtHtmlSanitizer sanitizer)
    {
        _store = store;
        _extractor = extractor;
        _sanitizer = sanitizer;
    }

    public async Task<ServiceResult<ExtractionResult>> Handle(ExtractEjtPdfCommand cmd, CancellationToken ct)
    {
        var issue = await _store.GetByIdAsync(cmd.Id);
        if (issue is null) return ServiceResult<ExtractionResult>.Fail("Issue not found.");

        var result = await _extractor.ExtractAsync(cmd.PdfBytes, cmd.FileName, issue.IssueName, ct);
        result.Data.TemplateId ??= "standard";

        // Auto-save extracted draft so preview/PDF download work immediately
        result.Data.SubjectSections = result.SubjectSections.ToArray();
        result.Data.Warnings = result.Warnings.ToArray();
        var saved = await _store.SaveContentAsync(cmd.Id, result.Data, cmd.FileName, cmd.PdfBytes);
        if (!saved.Succeeded) return ServiceResult<ExtractionResult>.Fail(saved.Errors);
        return ServiceResult<ExtractionResult>.Ok(result);
    }
}

public record SubmitEjtForReviewCommand(int Id) : IRequest<ServiceResult<EjtIssueSummaryDto>>;

public class SubmitEjtForReviewHandler : IRequestHandler<SubmitEjtForReviewCommand, ServiceResult<EjtIssueSummaryDto>>
{
    private readonly IEjtWorkflowAdapter _workflow;
    public SubmitEjtForReviewHandler(IEjtWorkflowAdapter workflow) => _workflow = workflow;

    public async Task<ServiceResult<EjtIssueSummaryDto>> Handle(SubmitEjtForReviewCommand cmd, CancellationToken ct)
    {
        var res = await _workflow.SubmitForReviewAsync(cmd.Id);
        return res.Succeeded && res.Value != null
            ? ServiceResult<EjtIssueSummaryDto>.Ok(res.Value.ToSummary())
            : ServiceResult<EjtIssueSummaryDto>.Fail(res.Errors);
    }
}

public record RequestEjtChangesCommand(int Id, string? Comment) : IRequest<ServiceResult<EjtIssueSummaryDto>>;

public class RequestEjtChangesHandler : IRequestHandler<RequestEjtChangesCommand, ServiceResult<EjtIssueSummaryDto>>
{
    private readonly IEjtWorkflowAdapter _workflow;
    public RequestEjtChangesHandler(IEjtWorkflowAdapter workflow) => _workflow = workflow;

    public async Task<ServiceResult<EjtIssueSummaryDto>> Handle(RequestEjtChangesCommand cmd, CancellationToken ct)
    {
        var res = await _workflow.RequestChangesAsync(cmd.Id, cmd.Comment);
        return res.Succeeded && res.Value != null
            ? ServiceResult<EjtIssueSummaryDto>.Ok(res.Value.ToSummary())
            : ServiceResult<EjtIssueSummaryDto>.Fail(res.Errors);
    }
}

public record ApproveEjtIssueCommand(int Id) : IRequest<ServiceResult<EjtIssueSummaryDto>>;

public class ApproveEjtIssueHandler : IRequestHandler<ApproveEjtIssueCommand, ServiceResult<EjtIssueSummaryDto>>
{
    private readonly IEjtWorkflowAdapter _workflow;
    public ApproveEjtIssueHandler(IEjtWorkflowAdapter workflow) => _workflow = workflow;

    public async Task<ServiceResult<EjtIssueSummaryDto>> Handle(ApproveEjtIssueCommand cmd, CancellationToken ct)
    {
        var res = await _workflow.ApproveAsync(cmd.Id);
        return res.Succeeded && res.Value != null
            ? ServiceResult<EjtIssueSummaryDto>.Ok(res.Value.ToSummary())
            : ServiceResult<EjtIssueSummaryDto>.Fail(res.Errors);
    }
}

public record DeleteEjtIssueCommand(int Id) : IRequest<ServiceResult>;

public class DeleteEjtIssueHandler : IRequestHandler<DeleteEjtIssueCommand, ServiceResult>
{
    private readonly IEjtIssueStore _store;
    public DeleteEjtIssueHandler(IEjtIssueStore store) => _store = store;

    public async Task<ServiceResult> Handle(DeleteEjtIssueCommand cmd, CancellationToken ct)
    {
        var res = await _store.DeleteAsync(cmd.Id);
        return res.Succeeded ? ServiceResult.Ok() : ServiceResult.Fail(res.Errors);
    }
}
