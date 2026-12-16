using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using XMLAutoTagger.Domain.Interfaces;

namespace XMLAutoTagger.Application.Features.SubsidiaryRecords.Queries
{
    public sealed record SearchSubsidiaryRecordsQuery(SubsidiaryFilter Filter) : IRequest<List<SubsidiarySummaryDto>>;
    public sealed record GetSubsidiaryRecordByIdQuery(Guid SubsidiaryLegislationId) : IRequest<SubsidiaryDetailDto?>;
    public sealed record GenerateSubsidiaryXmlQuery(Guid SubsidiaryLegislationId) : IRequest<string?>;
    public sealed record GetStoredSubsidiaryPdfQuery(Guid SubsidiaryLegislationId) : IRequest<(byte[] Bytes, string FileName)?>;

    public sealed class SearchSubsidiaryRecordsQueryHandler : IRequestHandler<SearchSubsidiaryRecordsQuery, List<SubsidiarySummaryDto>>
    {
        private readonly IApplicationDbContext _context;

        public SearchSubsidiaryRecordsQueryHandler(IApplicationDbContext context) => _context = context;

        public async Task<List<SubsidiarySummaryDto>> Handle(SearchSubsidiaryRecordsQuery request, CancellationToken ct)
        {
            var f = request.Filter;
            var query = _context.SubsidiaryLegislations.AsNoTracking()
                .Where(l => l.DeletedAt == null && l.Active);

            if (!string.IsNullOrWhiteSpace(f.PuKind))
            {
                var pk = f.PuKind.Trim().ToUpperInvariant();
                query = query.Where(l => l.PuKind == pk);
            }
            if (!string.IsNullOrWhiteSpace(f.Language))
            {
                var lang = f.Language.Trim().ToUpperInvariant();
                query = query.Where(l => l.Language != null && l.Language.ToUpper() == lang);
            }
            if (f.SubjectId.HasValue)
                query = query.Where(l => l.ActSubjectsId == f.SubjectId.Value);
            if (f.CreatedBy.HasValue)
                query = query.Where(l => l.CreatedBy == f.CreatedBy.Value);
            if (!string.IsNullOrWhiteSpace(f.StatusCode))
            {
                var sc = f.StatusCode.Trim();
                query = query.Where(l => l.DocumentFiles.Any(df => df.DeletedAt == null && df.ExtractionStatus.StatusCode == sc));
            }
            if (!string.IsNullOrWhiteSpace(f.Query))
            {
                var qLower = f.Query.Trim().ToLowerInvariant();
                query = query.Where(l =>
                    (l.Number != null && l.Number.ToLower().Contains(qLower)) ||
                    (l.Title != null && l.Title.ToLower().Contains(qLower)) ||
                    (l.PrincipalActNo != null && l.PrincipalActNo.ToLower().Contains(qLower)) ||
                    l.Sections.Any(s => s.DeletedAt == null && (
                        (s.SectionTitle != null && s.SectionTitle.ToLower().Contains(qLower)) ||
                        s.Paragraphs.Any(p => p.DeletedAt == null && p.Content != null && p.Content.ToLower().Contains(qLower)))) ||
                    l.Schedules.Any(sc => sc.DeletedAt == null && sc.ContentText != null && sc.ContentText.ToLower().Contains(qLower)));
            }

            var limit = Math.Clamp(f.Limit, 1, 500);
            var rows = await query
                .OrderByDescending(l => l.UpdatedAt)
                .Take(limit)
                .Select(l => new
                {
                    l.SubsidiaryLegislationId,
                    l.PuKind,
                    l.LegislationLevel,
                    l.Number,
                    l.Title,
                    l.Language,
                    l.LegislationType,
                    l.PrincipalActNo,
                    l.VersionNumber,
                    l.VersionLabel,
                    l.GazetteDate,
                    l.InForceFrom,
                    SubjectName = l.ActSubject != null ? l.ActSubject.ActSubjectsName : null,
                    LatestFile = l.DocumentFiles.Where(df => df.DeletedAt == null).OrderByDescending(df => df.CreatedAt)
                        .Select(df => new { df.OriginalFileName, StatusCode = df.ExtractionStatus.StatusCode, StatusName = df.ExtractionStatus.DisplayName })
                        .FirstOrDefault(),
                    SectionCount = l.Sections.Count(s => s.DeletedAt == null),
                    ScheduleCount = l.Schedules.Count(sc => sc.DeletedAt == null),
                    CreatedBy = l.CreatedBy ?? Guid.Empty,
                    CreatedByName = _context.Users.Where(u => u.UserId == l.CreatedBy).Select(u => u.FullName).FirstOrDefault(),
                    l.CreatedAt,
                    l.UpdatedAt
                })
                .ToListAsync(ct);

            return rows.Select(r => new SubsidiarySummaryDto(
                r.SubsidiaryLegislationId, r.PuKind, r.LegislationLevel, r.Number, r.Title, r.Language,
                r.LegislationType, r.PrincipalActNo, r.VersionNumber, r.VersionLabel, r.GazetteDate, r.InForceFrom,
                r.SubjectName, r.LatestFile?.StatusCode, r.LatestFile?.StatusName, r.LatestFile?.OriginalFileName,
                r.SectionCount, r.ScheduleCount, r.CreatedBy, r.CreatedByName, r.CreatedAt, r.UpdatedAt)).ToList();
        }
    }

    public sealed class GetSubsidiaryRecordByIdQueryHandler : IRequestHandler<GetSubsidiaryRecordByIdQuery, SubsidiaryDetailDto?>
    {
        private readonly IApplicationDbContext _context;

        public GetSubsidiaryRecordByIdQueryHandler(IApplicationDbContext context) => _context = context;

        public async Task<SubsidiaryDetailDto?> Handle(GetSubsidiaryRecordByIdQuery req, CancellationToken ct)
        {
            var l = await _context.SubsidiaryLegislations.AsNoTracking()
                .FirstOrDefaultAsync(x => x.SubsidiaryLegislationId == req.SubsidiaryLegislationId && x.DeletedAt == null, ct);
            if (l == null) return null;

            var createdByName = l.CreatedBy.HasValue
                ? await _context.Users.AsNoTracking().Where(u => u.UserId == l.CreatedBy.Value).Select(u => u.FullName).FirstOrDefaultAsync(ct)
                : null;

            var preambles = await _context.SubsidiaryPreambles.AsNoTracking()
                .Where(p => p.SubsidiaryLegislationId == l.SubsidiaryLegislationId && p.DeletedAt == null)
                .OrderBy(p => p.ParaOrder)
                .Select(p => new SubsidiaryPreambleDto(p.SubsidiaryPreambleId, p.ParaOrder, p.Content ?? ""))
                .ToListAsync(ct);

            var sections = await _context.SubsidiarySections.AsNoTracking()
                .Where(s => s.SubsidiaryLegislationId == l.SubsidiaryLegislationId && s.DeletedAt == null)
                .OrderBy(s => s.SectionOrder)
                .Select(s => new SubsidiarySectionDto(
                    s.SubsidiarySectionId, s.SectionOrder, s.SectionNo, s.SectionTitle,
                    s.Paragraphs.Where(p => p.DeletedAt == null).OrderBy(p => p.ParaOrder)
                        .Select(p => new SubsidiaryParaDto(p.SubsidiarySectionParaId, p.ParaOrder, p.Content ?? "")).ToList()))
                .ToListAsync(ct);

            var schedules = await _context.SubsidiarySchedules.AsNoTracking()
                .Where(sc => sc.SubsidiaryLegislationId == l.SubsidiaryLegislationId && sc.DeletedAt == null)
                .OrderBy(sc => sc.ScheduleOrder)
                .Select(sc => new SubsidiaryScheduleDto(
                    sc.SubsidiaryScheduleId, sc.ScheduleOrder, sc.ScheduleType, sc.ScheduleLabel, sc.ScheduleTitle, sc.ContentText, sc.ContentHtml,
                    sc.Tables.Where(t => t.DeletedAt == null).OrderBy(t => t.TableOrder)
                        .Select(t => new SubsidiaryTableDto(t.SubsidiaryScheduleTableId, t.TableOrder, t.TableTitle, t.RowCount, t.ColCount, t.TableHtml)).ToList()))
                .ToListAsync(ct);

            var df = await _context.SubsidiaryDocumentFiles.AsNoTracking()
                .Include(f => f.ExtractionStatus)
                .Where(f => f.SubsidiaryLegislationId == l.SubsidiaryLegislationId && f.DeletedAt == null)
                .OrderByDescending(f => f.CreatedAt)
                .FirstOrDefaultAsync(ct);

            SubsidiaryFileDto? docFile = df == null ? null : new SubsidiaryFileDto(
                df.SubsidiaryDocumentFileId, df.ExtractionStatus.StatusCode, df.ExtractionStatus.DisplayName,
                df.OriginalFileName, df.StorageKey, df.ByteCount,
                df.Sha256Digest != null ? Convert.ToHexString(df.Sha256Digest).ToLowerInvariant() : null, df.CreatedAt);

            return new SubsidiaryDetailDto(
                l.SubsidiaryLegislationId, l.PuKind, l.LegislationLevel, l.WebsiteList, l.LegislationType,
                l.LegislationSubject, l.LegislationCategory, l.Country, l.Language, l.Number, l.Title,
                l.PrincipalActNo, l.PrincipalActTitle, l.PrincipalLegislationId,
                l.InForceFrom, l.GazetteDate, l.MadeDate, l.Signatory, l.VersionNumber, l.VersionLabel,
                l.ActSubjectsId, l.CreatedBy ?? Guid.Empty, createdByName, l.CreatedAt, l.UpdatedAt,
                preambles, sections, schedules, docFile);
        }
    }

    public sealed class GenerateSubsidiaryXmlQueryHandler : IRequestHandler<GenerateSubsidiaryXmlQuery, string?>
    {
        private readonly IMediator _mediator;
        public GenerateSubsidiaryXmlQueryHandler(IMediator mediator) => _mediator = mediator;

        public async Task<string?> Handle(GenerateSubsidiaryXmlQuery request, CancellationToken ct)
        {
            var detail = await _mediator.Send(new GetSubsidiaryRecordByIdQuery(request.SubsidiaryLegislationId), ct);
            if (detail == null) return null;

            var prefix = string.Equals(detail.Language, "MALAY", StringComparison.OrdinalIgnoreCase) ? "MY_BM" : "MY_FS";
            var year = (detail.GazetteDate ?? detail.InForceFrom ?? DateTime.UtcNow).Year;
            var numDigits = new string((detail.Number ?? "0").Split('/')[0].Where(char.IsDigit).ToArray());
            if (string.IsNullOrEmpty(numDigits)) numDigits = "0";
            var rootName = $"{prefix}_{detail.PuKind}_{year}_{numDigits}";

            var legEl = new XElement("LEGISLATION",
                new XAttribute("LEVEL", detail.LegislationLevel),
                new XElement("WEBSITELIST", detail.WebsiteList ?? "CLJLAW,CLJPRIME"),
                new XElement("TYPE", detail.LegislationType ?? "ORD"),
                new XElement("SUBJECT", detail.LegislationSubject ?? ""),
                new XElement("CATEGORY", detail.LegislationCategory ?? "CLJCOM"),
                new XElement("COUNTRY", detail.Country ?? "MALAYSIA"),
                new XElement("LANGUAGE", detail.Language ?? "ENGLISH"),
                new XElement("NUMBER", detail.Number ?? ""),
                new XElement("TITLE", detail.Title ?? ""),
                new XElement("PRINCIPALACTNO", detail.PrincipalActNo ?? ""),
                new XElement("PRINCIPALACTTITLE", detail.PrincipalActTitle ?? ""),
                new XElement("INFORCEFROM", detail.InForceFrom?.ToString("dd MMMM yyyy", CultureInfo.InvariantCulture) ?? ""),
                new XElement("GAZETTEDATE", detail.GazetteDate?.ToString("dd MMMM yyyy", CultureInfo.InvariantCulture) ?? ""));

            if (detail.Preamble.Count > 0)
                legEl.Add(new XElement("PREAMBLE", detail.Preamble.Select(p => new XElement("p", p.Content))));

            foreach (var s in detail.Sections)
            {
                var secEl = new XElement("SECTION",
                    new XElement("p", new XElement("b", new XElement("SNO", s.SectionNo ?? ""), new XElement("ST", s.SectionTitle ?? ""))));
                foreach (var p in s.Paragraphs) secEl.Add(new XElement("p", p.Content));
                legEl.Add(secEl);
            }

            foreach (var sc in detail.Schedules)
            {
                var schEl = new XElement(sc.ScheduleType.ToUpperInvariant());
                if (!string.IsNullOrWhiteSpace(sc.ScheduleLabel)) schEl.Add(new XElement("LABEL", sc.ScheduleLabel));
                if (!string.IsNullOrWhiteSpace(sc.ScheduleTitle)) schEl.Add(new XElement("TITLE", sc.ScheduleTitle));
                if (!string.IsNullOrWhiteSpace(sc.ContentText)) schEl.Add(new XElement("p", sc.ContentText));
                legEl.Add(schEl);
            }

            var doc = new XDocument(
                new XDeclaration("1.0", "UTF-8", null),
                new XComment(" This document was regenerated from PostgreSQL subsidiary.* tables via EF Core. "),
                new XElement(rootName, legEl));

            return $"{doc.Declaration}\n{doc.ToString(SaveOptions.None)}";
        }
    }

    public sealed class GetStoredSubsidiaryPdfQueryHandler : IRequestHandler<GetStoredSubsidiaryPdfQuery, (byte[] Bytes, string FileName)?>
    {
        private readonly IApplicationDbContext _context;
        private readonly string _storageRoot;

        public GetStoredSubsidiaryPdfQueryHandler(IApplicationDbContext context, IConfiguration configuration)
        {
            _context = context;
            var outputDir = configuration["OcrSettings:OutputDirectory"] ?? Path.Combine(AppContext.BaseDirectory, "Output");
            _storageRoot = Path.Combine(outputDir, "subsidiary_pdfs");
        }

        public async Task<(byte[] Bytes, string FileName)?> Handle(GetStoredSubsidiaryPdfQuery req, CancellationToken ct)
        {
            var df = await _context.SubsidiaryDocumentFiles.AsNoTracking()
                .Where(f => f.SubsidiaryLegislationId == req.SubsidiaryLegislationId && f.DeletedAt == null)
                .OrderByDescending(f => f.CreatedAt)
                .Select(f => new { f.OriginalFileName, f.StorageKey })
                .FirstOrDefaultAsync(ct);

            if (df == null) return null;
            var diskPath = Path.Combine(_storageRoot, df.StorageKey.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(diskPath)) return null;
            return (await File.ReadAllBytesAsync(diskPath, ct), df.OriginalFileName);
        }
    }
}
