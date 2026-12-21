using EjtAdmin.Application.Common.Interfaces;
using EjtAdmin.Application.Features.EjtIssues;

namespace EjtAdmin.Infrastructure.Extraction;

public class PdfExtractionService : IEjtPdfExtractionService
{
    private readonly IEjtPdfLineReader _reader;
    public PdfExtractionService(IEjtPdfLineReader reader) => _reader = reader;

    public Task<ExtractionResult> ExtractAsync(byte[] pdfBytes, string fileName, string fallbackCitation, CancellationToken ct = default) =>
        Task.Run(() => EjtPdfParser.Parse(_reader.Read(pdfBytes), fileName, fallbackCitation), ct);
}
