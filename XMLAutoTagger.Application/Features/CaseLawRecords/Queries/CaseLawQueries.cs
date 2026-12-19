using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using XMLAutoTagger.Domain.Interfaces;

namespace XMLAutoTagger.Application.Features.CaseLawRecords.Queries
{
    public sealed record SearchCaseJudgmentsQuery(CaseLawFilter Filter) : IRequest<List<CaseJudgmentSummaryDto>>;
    public sealed record GetCaseJudgmentByIdQuery(Guid CaseJudgmentId) : IRequest<CaseJudgmentDetailDto?>;
    public sealed record GetCaseXmlQuery(Guid CaseJudgmentId) : IRequest<(string FileName, string XmlContent)?>;
    public sealed record GetCasePdfFileQuery(Guid FileId) : IRequest<(string FileName, byte[] Bytes)?>;

    public sealed class SearchCaseJudgmentsQueryHandler : IRequestHandler<SearchCaseJudgmentsQuery, List<CaseJudgmentSummaryDto>>
    {
        private readonly IApplicationDbContext _context;

        public SearchCaseJudgmentsQueryHandler(IApplicationDbContext context) => _context = context;

        public async Task<List<CaseJudgmentSummaryDto>> Handle(SearchCaseJudgmentsQuery req, CancellationToken ct)
        {
            var f = req.Filter ?? new CaseLawFilter();

            var query = _context.CaseRecords.AsNoTracking()
                .Where(c => c.DeletedAt == null && c.Active);

            if (!string.IsNullOrWhiteSpace(f.PublicationType))
                query = query.Where(c => c.PublicationType == f.PublicationType.Trim().ToUpper());

            if (f.CreatedBy.HasValue)
                query = query.Where(c => c.CreatedBy == f.CreatedBy.Value);

            if (!string.IsNullOrWhiteSpace(f.Language))
            {
                var lang = f.Language.Trim().ToUpper();
                query = query.Where(c => c.Language != null &&
                    (c.Language.LanguageCode.ToUpper() == lang || c.Language.XmlLanguageLabel.ToUpper() == lang));
            }

            if (!string.IsNullOrWhiteSpace(f.StatusCode))
            {
                var st = f.StatusCode.Trim().ToUpper();
                query = query.Where(c => c.Status != null && c.Status.CaseStatusCode.ToUpper() == st);
            }

            if (f.JurisdictionId.HasValue)
                query = query.Where(c => c.JurisdictionId == f.JurisdictionId.Value);

            if (f.JudgeId.HasValue)
                query = query.Where(c => c.Variants.Any(v => v.DeletedAt == null && v.Judges.Any(j => j.DeletedAt == null && j.JudgeId == f.JudgeId.Value)));

            if (!string.IsNullOrWhiteSpace(f.JudgeName))
            {
                var jn = f.JudgeName.Trim().ToLower();
                query = query.Where(c => c.Variants.Any(v => v.DeletedAt == null && v.Judges.Any(j => j.DeletedAt == null &&
                    (j.JudgeRawText.ToLower().Contains(jn) || (j.Judge != null && j.Judge.JudgeName.ToLower().Contains(jn))))));
            }

            if (f.FromYear.HasValue)
            {
                var fromDate = new DateOnly(f.FromYear.Value, 1, 1);
                var fromDt = new DateTime(f.FromYear.Value, 1, 1, 0, 0, 0, DateTimeKind.Utc);
                query = query.Where(c => (c.JudgementDate != null && c.JudgementDate >= fromDate) || (c.JudgementDate == null && c.CreatedAt >= fromDt));
            }

            if (f.ToYear.HasValue)
            {
                var toDate = new DateOnly(f.ToYear.Value, 12, 31);
                var toDt = new DateTime(f.ToYear.Value, 12, 31, 23, 59, 59, DateTimeKind.Utc);
                query = query.Where(c => (c.JudgementDate != null && c.JudgementDate <= toDate) || (c.JudgementDate == null && c.CreatedAt <= toDt));
            }

            if (!string.IsNullOrWhiteSpace(f.Query))
            {
                var q = f.Query.Trim().ToLower();
                query = query.Where(c => c.Variants.Any(v => v.DeletedAt == null && (
                    v.CaseNumberValue.ToLower().Contains(q) ||
                    v.CourtNormalizedText.ToLower().Contains(q) ||
                    (v.CitationText != null && v.CitationText.ToLower().Contains(q)) ||
                    (v.DocumentReference != null && v.DocumentReference.ToLower().Contains(q)) ||
                    (v.Title != null && v.Title.TitleText.ToLower().Contains(q)) ||
                    v.Parties.Any(p => p.DeletedAt == null && p.PartyName.ToLower().Contains(q)) ||
                    v.Judges.Any(j => j.DeletedAt == null && (j.JudgeRawText.ToLower().Contains(q) || (j.Judge != null && j.Judge.JudgeName.ToLower().Contains(q)))) ||
                    v.Paragraphs.Any(p => p.DeletedAt == null && p.Content.ToLower().Contains(q)))));
            }

            var list = await query
                .OrderByDescending(c => c.UpdatedAt)
                .Take(Math.Clamp(f.Limit, 1, 500))
                .Select(c => new
                {
                    c.CaseId,
                    c.PublicationType,
                    LangName = c.Language != null ? c.Language.XmlLanguageLabel : "ENGLISH",
                    StatusCode = c.Status != null ? c.Status.CaseStatusCode : "IMPORTED",
                    StatusName = c.Status != null ? c.Status.CaseStatusName : "Imported",
                    CreatedBy = c.CreatedBy ?? Guid.Empty,
                    CreatedByName = _context.Users.Where(u => u.UserId == c.CreatedBy).Select(u => u.FullName).FirstOrDefault(),
                    c.CreatedAt,
                    c.UpdatedAt,
                    Variant = c.Variants.Where(v => v.DeletedAt == null).OrderByDescending(v => v.IsPrimary).Select(v => new
                    {
                        v.DocumentReference,
                        v.CaseNumberValue,
                        v.CaseNumberDisplay,
                        Title = v.Title != null ? v.Title.TitleText : v.CitationText,
                        v.CourtNormalizedText,
                        v.JudgementDateRaw,
                        Judge = v.Judges.Where(j => j.DeletedAt == null).OrderBy(j => j.JudgeOrder).Select(j => j.JudgeRawText).FirstOrDefault(),
                        PartyCount = v.Parties.Count(p => p.DeletedAt == null),
                        ParaCount = v.Paragraphs.Count(p => p.DeletedAt == null),
                        TableCount = v.ExtractedTables.Count(t => t.DeletedAt == null),
                        OrigFile = v.DocumentFiles.Where(df => df.DeletedAt == null).OrderByDescending(df => df.CreatedAt).Select(df => df.OriginalFileName).FirstOrDefault()
                    }).FirstOrDefault()
                })
                .ToListAsync(ct);

            return list.Select(x => new CaseJudgmentSummaryDto(
                x.CaseId,
                x.PublicationType,
                x.Variant?.DocumentReference,
                x.Variant?.CaseNumberValue,
                x.Variant?.CaseNumberDisplay,
                x.Variant?.Title,
                null,
                x.Variant?.CourtNormalizedText,
                null,
                x.Variant?.Judge,
                x.Variant?.JudgementDateRaw,
                x.LangName,
                0,
                x.Variant?.TableCount ?? 0,
                1,
                "v1",
                false,
                x.StatusCode,
                x.StatusName,
                x.Variant?.OrigFile,
                x.Variant?.PartyCount ?? 0,
                x.Variant?.ParaCount ?? 0,
                x.CreatedBy,
                x.CreatedByName,
                x.CreatedAt,
                x.UpdatedAt)).ToList();
        }
    }

    public sealed class GetCaseJudgmentByIdQueryHandler : IRequestHandler<GetCaseJudgmentByIdQuery, CaseJudgmentDetailDto?>
    {
        private readonly IApplicationDbContext _context;

        public GetCaseJudgmentByIdQueryHandler(IApplicationDbContext context) => _context = context;

        public async Task<CaseJudgmentDetailDto?> Handle(GetCaseJudgmentByIdQuery req, CancellationToken ct)
        {
            var c = await _context.CaseRecords.AsNoTracking()
                .Include(x => x.Language)
                .Include(x => x.Variants.Where(v => v.DeletedAt == null))
                    .ThenInclude(v => v.Title)
                .Include(x => x.Variants.Where(v => v.DeletedAt == null))
                    .ThenInclude(v => v.Parties.Where(p => p.DeletedAt == null))
                        .ThenInclude(p => p.PartyRole)
                .Include(x => x.Variants.Where(v => v.DeletedAt == null))
                    .ThenInclude(v => v.Judges.Where(j => j.DeletedAt == null))
                .Include(x => x.Variants.Where(v => v.DeletedAt == null))
                    .ThenInclude(v => v.Paragraphs.Where(p => p.DeletedAt == null))
                .Include(x => x.Variants.Where(v => v.DeletedAt == null))
                    .ThenInclude(v => v.ExtractedTables.Where(t => t.DeletedAt == null))
                .Include(x => x.Variants.Where(v => v.DeletedAt == null))
                    .ThenInclude(v => v.DocumentFiles.Where(f => f.DeletedAt == null))
                .FirstOrDefaultAsync(x => x.CaseId == req.CaseJudgmentId && x.DeletedAt == null, ct);

            if (c == null) return null;

            var v = c.Variants.OrderByDescending(x => x.IsPrimary).FirstOrDefault();
            var userName = await _context.Users.AsNoTracking()
                .Where(u => u.UserId == c.CreatedBy).Select(u => u.FullName).FirstOrDefaultAsync(ct);

            var parties = v?.Parties.OrderBy(p => p.PartyOrder).Select(p => new CasePartyDto(
                p.CasePartyId, p.PartyOrder, p.PartyName, p.PartyRoleRawText ?? p.PartyRole?.PartyRoleName,
                p.RegistrationNoText, p.RegistrationLabelText, null)).ToList() ?? new();

            var structures = v?.Paragraphs.OrderBy(p => p.ParagraphOrder).Select(p => new CaseStructureDto(
                p.CaseParagraphId, p.ParagraphOrder, p.ElementType, p.ParagraphNo, null, p.Content, null)).ToList() ?? new();

            var tables = v?.ExtractedTables.OrderBy(t => t.TableOrder).Select(t => new CaseExtractedTableDto(
                t.CaseExtractedTableId, t.TableOrder, t.PageNumber, null, t.RowCount, t.ColCount, t.TableHtml, null)).ToList() ?? new();

            var files = v?.DocumentFiles.OrderByDescending(f => f.CreatedAt).Select(f => new CaseFileDto(
                f.CaseDocumentFileId, "EXTRACTED", "Extracted", f.OriginalFileName, f.PdfStoragePath ?? "", f.ByteCount, null, f.CreatedAt)).ToList() ?? new();

            return new CaseJudgmentDetailDto(
                c.CaseId,
                c.PublicationType,
                v?.CourtId?.ToString(),
                null,
                null,
                null,
                false,
                v?.DocumentReference,
                v?.CaseNumberValue,
                v?.CaseNumberDisplay,
                null,
                v?.Title?.TitleText ?? v?.CitationText,
                v?.CourtNormalizedText,
                v?.Country,
                v?.Judges.OrderBy(j => j.JudgeOrder).Select(j => j.JudgeRawText).FirstOrDefault(),
                v?.JudgementDateRaw,
                v?.CounselText,
                null,
                c.Language?.XmlLanguageLabel ?? "ENGLISH",
                null,
                null,
                false,
                false,
                null,
                0,
                tables.Count,
                1,
                "v1",
                c.CreatedBy ?? Guid.Empty,
                userName,
                c.CreatedAt,
                c.UpdatedAt,
                parties,
                structures,
                tables,
                files);
        }
    }

    public sealed class GetCaseXmlQueryHandler : IRequestHandler<GetCaseXmlQuery, (string FileName, string XmlContent)?>
    {
        private readonly IApplicationDbContext _context;

        public GetCaseXmlQueryHandler(IApplicationDbContext context) => _context = context;

        public async Task<(string FileName, string XmlContent)?> Handle(GetCaseXmlQuery req, CancellationToken ct)
        {
            var file = await _context.CaseDocumentFiles.AsNoTracking()
                .Where(f => f.DeletedAt == null && f.Variant != null && f.Variant.CaseId == req.CaseJudgmentId)
                .OrderByDescending(f => f.CreatedAt)
                .FirstOrDefaultAsync(ct);

            if (file == null || string.IsNullOrEmpty(file.XmlContent)) return null;
            return (file.XmlFileName ?? $"{req.CaseJudgmentId:N}.xml", file.XmlContent);
        }
    }

    public sealed class GetCasePdfFileQueryHandler : IRequestHandler<GetCasePdfFileQuery, (string FileName, byte[] Bytes)?>
    {
        private readonly IApplicationDbContext _context;

        public GetCasePdfFileQueryHandler(IApplicationDbContext context) => _context = context;

        public async Task<(string FileName, byte[] Bytes)?> Handle(GetCasePdfFileQuery req, CancellationToken ct)
        {
            var file = await _context.CaseDocumentFiles.AsNoTracking()
                .Where(f => f.DeletedAt == null && (f.CaseDocumentFileId == req.FileId || (f.Variant != null && f.Variant.CaseId == req.FileId)))
                .OrderByDescending(f => f.CreatedAt)
                .FirstOrDefaultAsync(ct);

            if (file == null || string.IsNullOrWhiteSpace(file.PdfStoragePath) || !File.Exists(file.PdfStoragePath))
                return null;

            return (file.OriginalFileName, await File.ReadAllBytesAsync(file.PdfStoragePath, ct));
        }
    }
}
