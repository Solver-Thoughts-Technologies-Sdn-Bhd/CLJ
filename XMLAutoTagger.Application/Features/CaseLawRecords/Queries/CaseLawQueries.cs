using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using XMLAutoTagger.Domain.Interfaces;

namespace XMLAutoTagger.Application.Features.CaseLawRecords.Queries
{
    public sealed record SearchCaseJudgmentsQuery(CaseLawFilter Filter) : IRequest<List<CaseJudgmentSummaryDto>>;
    public sealed record GetCaseJudgmentByIdQuery(Guid CaseJudgmentId) : IRequest<CaseJudgmentDetailDto?>;
    public sealed record GenerateCaseJudgmentXmlQuery(Guid CaseJudgmentId) : IRequest<string?>;
    public sealed record GetStoredCaseJudgmentPdfQuery(Guid CaseJudgmentId) : IRequest<(byte[] Bytes, string FileName)?>;

    public sealed class SearchCaseJudgmentsQueryHandler : IRequestHandler<SearchCaseJudgmentsQuery, List<CaseJudgmentSummaryDto>>
    {
        private readonly IApplicationDbContext _context;
        public SearchCaseJudgmentsQueryHandler(IApplicationDbContext context) => _context = context;

        public async Task<List<CaseJudgmentSummaryDto>> Handle(SearchCaseJudgmentsQuery request, CancellationToken ct)
        {
            var f = request.Filter;
            var query = _context.CaseJudgments.AsNoTracking()
                .Where(j => j.DeletedAt == null && j.Active);

            if (!string.IsNullOrWhiteSpace(f.PublicationType))
            {
                var pt = f.PublicationType.Trim().ToUpperInvariant();
                query = query.Where(j => j.PublicationType == pt);
            }
            if (!string.IsNullOrWhiteSpace(f.CourtId))
            {
                var cid = f.CourtId.Trim().ToUpperInvariant();
                query = query.Where(j => j.CourtId != null && j.CourtId.ToUpper() == cid);
            }
            if (!string.IsNullOrWhiteSpace(f.Language))
            {
                var lang = f.Language.Trim().ToUpperInvariant();
                query = query.Where(j => j.Language != null && j.Language.ToUpper() == lang);
            }
            if (f.CreatedBy.HasValue)
                query = query.Where(j => j.CreatedBy == f.CreatedBy.Value);

            if (!string.IsNullOrWhiteSpace(f.StatusCode))
            {
                var sc = f.StatusCode.Trim();
                query = query.Where(j => j.DocumentFiles.Any(df => df.DeletedAt == null && df.ExtractionStatus.StatusCode == sc));
            }
            if (!string.IsNullOrWhiteSpace(f.Query))
            {
                var qLower = f.Query.Trim().ToLowerInvariant();
                query = query.Where(j =>
                    (j.DocumentId != null && j.DocumentId.ToLower().Contains(qLower)) ||
                    (j.CaseNumber != null && j.CaseNumber.ToLower().Contains(qLower)) ||
                    (j.Title != null && j.Title.ToLower().Contains(qLower)) ||
                    (j.Court != null && j.Court.ToLower().Contains(qLower)) ||
                    (j.Judge != null && j.Judge.ToLower().Contains(qLower)) ||
                    j.Parties.Any(p => p.DeletedAt == null && p.PartyName.ToLower().Contains(qLower)) ||
                    j.Structures.Any(s => s.DeletedAt == null && s.Content != null && s.Content.ToLower().Contains(qLower)));
            }

            var limit = Math.Clamp(f.Limit, 1, 500);
            var rows = await query
                .OrderByDescending(j => j.UpdatedAt)
                .Take(limit)
                .Select(j => new
                {
                    j.CaseJudgmentId,
                    j.PublicationType,
                    j.DocumentId,
                    j.CaseNumber,
                    j.CaseNumberDisplay,
                    j.Title,
                    j.CourtId,
                    j.Court,
                    j.TrialType,
                    j.Judge,
                    j.JudgmentDate,
                    j.Language,
                    j.PageCount,
                    j.ExtractedTableCount,
                    j.VersionNumber,
                    j.VersionLabel,
                    j.NeedsReview,
                    LatestFile = j.DocumentFiles.Where(df => df.DeletedAt == null).OrderByDescending(df => df.CreatedAt)
                        .Select(df => new { df.OriginalFileName, StatusCode = df.ExtractionStatus.StatusCode, StatusName = df.ExtractionStatus.DisplayName })
                        .FirstOrDefault(),
                    PartyCount = j.Parties.Count(p => p.DeletedAt == null),
                    StructureCount = j.Structures.Count(s => s.DeletedAt == null),
                    CreatedBy = j.CreatedBy ?? Guid.Empty,
                    CreatedByName = _context.Users.Where(u => u.UserId == j.CreatedBy).Select(u => u.FullName).FirstOrDefault(),
                    j.CreatedAt,
                    j.UpdatedAt
                })
                .ToListAsync(ct);

            return rows.Select(r => new CaseJudgmentSummaryDto(
                r.CaseJudgmentId, r.PublicationType, r.DocumentId, r.CaseNumber, r.CaseNumberDisplay,
                r.Title, r.CourtId, r.Court, r.TrialType, r.Judge, r.JudgmentDate, r.Language,
                r.PageCount, r.ExtractedTableCount, r.VersionNumber, r.VersionLabel, r.NeedsReview,
                r.LatestFile?.StatusCode, r.LatestFile?.StatusName, r.LatestFile?.OriginalFileName,
                r.PartyCount, r.StructureCount, r.CreatedBy, r.CreatedByName, r.CreatedAt, r.UpdatedAt)).ToList();
        }
    }

    public sealed class GetCaseJudgmentByIdQueryHandler : IRequestHandler<GetCaseJudgmentByIdQuery, CaseJudgmentDetailDto?>
    {
        private readonly IApplicationDbContext _context;
        public GetCaseJudgmentByIdQueryHandler(IApplicationDbContext context) => _context = context;

        public async Task<CaseJudgmentDetailDto?> Handle(GetCaseJudgmentByIdQuery request, CancellationToken ct)
        {
            var j = await _context.CaseJudgments.AsNoTracking()
                .Include(x => x.Parties.Where(p => p.DeletedAt == null))
                .Include(x => x.Structures.Where(s => s.DeletedAt == null))
                .Include(x => x.ExtractedTables.Where(t => t.DeletedAt == null))
                .Include(x => x.DocumentFiles.Where(f => f.DeletedAt == null)).ThenInclude(f => f.ExtractionStatus)
                .FirstOrDefaultAsync(x => x.CaseJudgmentId == request.CaseJudgmentId && x.DeletedAt == null, ct);

            if (j == null) return null;

            var createdByName = await _context.Users.AsNoTracking()
                .Where(u => u.UserId == j.CreatedBy)
                .Select(u => u.FullName)
                .FirstOrDefaultAsync(ct);

            return new CaseJudgmentDetailDto(
                j.CaseJudgmentId, j.PublicationType, j.CourtId, j.DetectedCourtId, j.TrialType,
                j.ClassificationSource, j.NeedsReview, j.DocumentId, j.CaseNumber, j.CaseNumberDisplay,
                j.CaseNumberLabel, j.Title, j.Court, j.Country, j.Judge, j.JudgmentDate, j.Counsel,
                j.ActNumber, j.Language, j.HeaderLanguage, j.CounselLanguage, j.LanguageOverridden,
                j.IsMixedLanguage, j.DetectionConfidence, j.PageCount, j.ExtractedTableCount,
                j.VersionNumber, j.VersionLabel, j.CreatedBy ?? Guid.Empty, createdByName,
                j.CreatedAt, j.UpdatedAt,
                j.Parties.OrderBy(p => p.PartyOrder)
                    .Select(p => new CasePartyDto(p.CasePartyId, p.PartyOrder, p.PartyName, p.PartyRole, p.CompanyNumber, p.RegistrationLabel, p.Details))
                    .ToList(),
                j.Structures.OrderBy(s => s.StructureOrder)
                    .Select(s => new CaseStructureDto(s.CaseStructureId, s.StructureOrder, s.StructureType, s.StructureNumber, s.HeadingText, s.Content, s.PageNumber))
                    .ToList(),
                j.ExtractedTables.OrderBy(t => t.TableOrder)
                    .Select(t => new CaseExtractedTableDto(t.CaseExtractedTableId, t.TableOrder, t.PageNumber, t.TableTitle, t.RowCount, t.ColCount, t.TableHtml, t.TableXml))
                    .ToList(),
                j.DocumentFiles.OrderByDescending(f => f.CreatedAt)
                    .Select(f => new CaseFileDto(f.CaseDocumentFileId, f.ExtractionStatus.StatusCode, f.ExtractionStatus.DisplayName, f.OriginalFileName, f.StorageKey, f.ByteCount, f.Sha256Digest != null ? Convert.ToHexString(f.Sha256Digest).ToLowerInvariant() : null, f.CreatedAt))
                    .ToList());
        }
    }

    public sealed class GenerateCaseJudgmentXmlQueryHandler : IRequestHandler<GenerateCaseJudgmentXmlQuery, string?>
    {
        private readonly IApplicationDbContext _context;
        public GenerateCaseJudgmentXmlQueryHandler(IApplicationDbContext context) => _context = context;

        public async Task<string?> Handle(GenerateCaseJudgmentXmlQuery request, CancellationToken ct)
        {
            var j = await _context.CaseJudgments.AsNoTracking()
                .Include(x => x.Parties.Where(p => p.DeletedAt == null))
                .Include(x => x.Structures.Where(s => s.DeletedAt == null))
                .Include(x => x.ExtractedTables.Where(t => t.DeletedAt == null))
                .FirstOrDefaultAsync(x => x.CaseJudgmentId == request.CaseJudgmentId && x.DeletedAt == null, ct);

            if (j == null) return null;

            var rootTag = string.IsNullOrWhiteSpace(j.DocumentId) ? $"{j.PublicationType}_CASE" : j.DocumentId.Replace(" ", "_");
            var caseEl = new XElement("CASE",
                new XAttribute("PUBLICATION", j.PublicationType),
                new XElement("DOCUMENTID", j.DocumentId ?? ""),
                new XElement("CASENUMBER", j.CaseNumberDisplay ?? j.CaseNumber ?? ""),
                new XElement("TITLE", j.Title ?? ""),
                new XElement("COURT", j.Court ?? ""),
                new XElement("COUNTRY", j.Country ?? "MALAYSIA"),
                new XElement("JUDGE", j.Judge ?? ""),
                new XElement("JUDGMENTDATE", j.JudgmentDate ?? ""),
                new XElement("LANGUAGE", j.Language ?? "ENGLISH"),
                new XElement("COUNSEL", j.Counsel ?? ""));

            if (j.Parties.Count > 0)
            {
                caseEl.Add(new XElement("PARTIES",
                    j.Parties.OrderBy(p => p.PartyOrder).Select(p =>
                        new XElement("PARTY",
                            new XAttribute("ROLE", p.PartyRole ?? ""),
                            new XElement("NAME", p.PartyName),
                            string.IsNullOrWhiteSpace(p.CompanyNumber) ? null! : new XElement("COMPANYNO", p.CompanyNumber)))));
            }

            if (j.Structures.Count > 0)
            {
                caseEl.Add(new XElement("BODY",
                    j.Structures.OrderBy(s => s.StructureOrder).Select(s =>
                        new XElement("STRUCTURE",
                            new XAttribute("TYPE", s.StructureType),
                            string.IsNullOrWhiteSpace(s.StructureNumber) ? null! : new XAttribute("NO", s.StructureNumber),
                            string.IsNullOrWhiteSpace(s.HeadingText) ? null! : new XElement("HEADING", s.HeadingText),
                            string.IsNullOrWhiteSpace(s.Content) ? null! : new XElement("p", s.Content)))));
            }

            var doc = new XDocument(new XDeclaration("1.0", "UTF-8", null), new XElement(rootTag, caseEl));
            return doc.ToString();
        }
    }

    public sealed class GetStoredCaseJudgmentPdfQueryHandler : IRequestHandler<GetStoredCaseJudgmentPdfQuery, (byte[] Bytes, string FileName)?>
    {
        private readonly IApplicationDbContext _context;
        private readonly string _storageRoot;

        public GetStoredCaseJudgmentPdfQueryHandler(IApplicationDbContext context, IConfiguration configuration)
        {
            _context = context;
            var outputDir = configuration["OcrSettings:OutputDirectory"] ?? Path.Combine(AppContext.BaseDirectory, "Output");
            _storageRoot = Path.Combine(outputDir, "caselaw_pdfs");
        }

        public async Task<(byte[] Bytes, string FileName)?> Handle(GetStoredCaseJudgmentPdfQuery request, CancellationToken ct)
        {
            var file = await _context.CaseDocumentFiles.AsNoTracking()
                .Where(f => f.CaseJudgmentId == request.CaseJudgmentId && f.DeletedAt == null)
                .OrderByDescending(f => f.CreatedAt)
                .FirstOrDefaultAsync(ct);

            if (file == null) return null;
            var fullPath = Path.Combine(_storageRoot, file.StorageKey);
            if (!File.Exists(fullPath)) return null;

            return (await File.ReadAllBytesAsync(fullPath, ct), file.OriginalFileName);
        }
    }
}
