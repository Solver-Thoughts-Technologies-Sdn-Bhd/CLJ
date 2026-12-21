using EjtAdmin.Application.Common;
using EjtAdmin.Application.Features.EjtIssues;
using EjtAdmin.Domain.Entities;
using EjtAdmin.Domain.Enums;

namespace EjtAdmin.Application.Common.Interfaces;

/// <summary>Storage contract: In-Memory now; swap to PostgreSQL (ejt.*) later with zero Application/UI changes.</summary>
public interface IEjtIssueStore
{
    Task<IReadOnlyList<EjtIssue>> GetAllAsync(EjtStatus? status = null, string? query = null, int? year = null);
    Task<EjtIssue?> GetByIdAsync(int id);
    Task<ServiceResult<EjtIssue>> CreateAsync(CreateEjtRequest request, string? createdByName = null);
    Task<ServiceResult<EjtIssue>> SaveContentAsync(int id, ExtractedEjtData data, string? originalFileName = null, byte[]? pdfBytes = null);
    Task<ServiceResult<EjtIssue>> DeleteAsync(int id);
}

/// <summary>Workflow contract: local transitions now; swap to shared workflow.* engine later.</summary>
public interface IEjtWorkflowAdapter
{
    Task<ServiceResult<EjtIssue>> SubmitForReviewAsync(int id);
    Task<ServiceResult<EjtIssue>> RequestChangesAsync(int id, string? comment);
    Task<ServiceResult<EjtIssue>> ApproveAsync(int id);
}

public interface IEjtTemplateService
{
    IReadOnlyList<WebpageTemplate> GetAll();
    WebpageTemplate? Find(string? id);
}

public interface IEjtPdfLineReader
{
    IReadOnlyList<PdfLine> Read(byte[] pdfBytes);
}

public interface IEjtPdfExtractionService
{
    Task<ExtractionResult> ExtractAsync(byte[] pdfBytes, string fileName, string fallbackCitation, CancellationToken ct = default);
}

public interface IEjtHtmlSanitizer
{
    string Sanitize(string? html);
}
