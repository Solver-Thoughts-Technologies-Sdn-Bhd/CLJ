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
using XMLAutoTagger.Application.Features.CaseLawRecords;
using XMLAutoTagger.Application.Features.CaseLawRecords.Queries;
using XMLAutoTagger.Application.Features.SubsidiaryRecords;
using XMLAutoTagger.Application.Features.SubsidiaryRecords.Queries;

namespace XMLAutoTagger.Application.Features.LegislationRecords.Queries
{
    public sealed class GetLegislationLookupsQueryHandler : IRequestHandler<GetLegislationLookupsQuery, LegislationLookupsDto>
    {
        private readonly IApplicationDbContext _context;

        public GetLegislationLookupsQueryHandler(IApplicationDbContext context) => _context = context;

        public async Task<LegislationLookupsDto> Handle(GetLegislationLookupsQuery request, CancellationToken ct)
        {
            var jurisdictions = await _context.Jurisdictions.AsNoTracking()
                .Where(x => x.DeletedAt == null && x.Active)
                .OrderBy(x => x.DisplayOrder)
                .Select(x => new JurisdictionDto(x.JurisdictionId, x.JurisdictionCode, x.JurisdictionName, x.DisplayOrder))
                .ToListAsync(ct);

            var categories = await _context.FileCategories.AsNoTracking()
                .Where(x => x.DeletedAt == null && x.Active)
                .OrderBy(x => x.CategoryNumber)
                .Select(x => new FileCategoryDto(x.FileCategoryId, x.JurisdictionId, x.CategoryCode, x.CategoryNumber, x.CategoryName, x.UsesImplicitType))
                .ToListAsync(ct);

            var types = await _context.FileTypes.AsNoTracking()
                .Where(x => x.DeletedAt == null && x.Active)
                .OrderBy(x => x.TypeName)
                .Select(x => new FileTypeDto(x.FileTypeId, x.FileCategoryId, x.TypeCode, x.TypeSuffix, x.TypeName, x.IsImplicit))
                .ToListAsync(ct);

            var statuses = await _context.ExtractionStatuses.AsNoTracking()
                .Where(x => x.DeletedAt == null && x.Active)
                .OrderBy(x => x.DisplayOrder)
                .Select(x => new ExtractionStatusDto(x.ExtractionStatusId, x.StatusCode, x.DisplayName, x.DisplayOrder))
                .ToListAsync(ct);

            var subjects = await _context.ActSubjects.AsNoTracking()
                .Where(x => x.DeletedAt == null && x.Active)
                .OrderBy(x => x.DisplayOrder).ThenBy(x => x.ActSubjectsName)
                .Select(x => new ActSubjectDto(x.ActSubjectsId, x.ActSubjectsCode, x.ActSubjectsName, x.DisplayOrder))
                .ToListAsync(ct);

            return new LegislationLookupsDto(jurisdictions, categories, types, statuses, subjects);
        }
    }

    public sealed class SearchLegislationRecordsQueryHandler : IRequestHandler<SearchLegislationRecordsQuery, List<LegislationRecordSummaryDto>>
    {
        private readonly IApplicationDbContext _context;

        public SearchLegislationRecordsQueryHandler(IApplicationDbContext context) => _context = context;

        public async Task<List<LegislationRecordSummaryDto>> Handle(SearchLegislationRecordsQuery request, CancellationToken ct)
        {
            var f = request.Filter;
            var query = _context.LegislationRecords.AsNoTracking()
                .Where(l => l.DeletedAt == null && l.Active);

            if (!string.IsNullOrWhiteSpace(f.Language))
            {
                var lang = f.Language.Trim().ToUpperInvariant();
                query = query.Where(l => l.Language != null && l.Language.ToUpper() == lang);
            }

            if (f.SubjectId.HasValue)
            {
                query = query.Where(l => l.ActSubjectsId == f.SubjectId.Value);
            }

            if (f.CreatedBy.HasValue)
            {
                query = query.Where(l => l.CreatedBy == f.CreatedBy.Value);
            }

            if (f.IsAmending.HasValue)
            {
                query = query.Where(l => l.LegislationAmend == f.IsAmending.Value);
            }

            if (!string.IsNullOrWhiteSpace(f.StatusCode))
            {
                var sc = f.StatusCode.Trim();
                query = query.Where(l => l.DocumentFiles
                    .Any(df => df.DeletedAt == null && df.ExtractionStatus.StatusCode == sc));
            }

            if (!string.IsNullOrWhiteSpace(f.Query))
            {
                var qLower = f.Query.Trim().ToLowerInvariant();
                query = query.Where(l =>
                    (l.Number != null && l.Number.ToLower().Contains(qLower)) ||
                    (l.Title != null && l.Title.ToLower().Contains(qLower)) ||
                    l.Sections.Any(s => s.DeletedAt == null && (
                        (s.SectionTitle != null && s.SectionTitle.ToLower().Contains(qLower)) ||
                        s.Paragraphs.Any(p => p.DeletedAt == null && p.Content != null && p.Content.ToLower().Contains(qLower))
                    )));
            }

            var limit = Math.Clamp(f.Limit, 1, 500);

            var rows = await query
                .OrderByDescending(l => l.UpdatedAt)
                .Take(limit)
                .Select(l => new
                {
                    l.LegislationId,
                    l.LegislationLevel,
                    l.LegislationAmend,
                    l.Number,
                    l.Title,
                    l.Language,
                    l.VersionNumber,
                    l.VersionLabel,
                    l.RoyalAssent,
                    l.InForceFrom,
                    l.GazetteDate,
                    SubjectName = l.ActSubject != null ? l.ActSubject.ActSubjectsName : null,
                    LatestFile = l.DocumentFiles
                        .Where(df => df.DeletedAt == null)
                        .OrderByDescending(df => df.CreatedAt)
                        .Select(df => new
                        {
                            df.OriginalFileName,
                            df.ByteCount,
                            StatusCode = df.ExtractionStatus.StatusCode,
                            StatusName = df.ExtractionStatus.DisplayName
                        })
                        .FirstOrDefault(),
                    SectionCount = l.Sections.Count(s => s.DeletedAt == null),
                    CreatedBy = l.CreatedBy ?? Guid.Empty,
                    CreatedByName = _context.Users
                        .Where(u => u.UserId == l.CreatedBy)
                        .Select(u => u.FullName)
                        .FirstOrDefault(),
                    l.CreatedAt,
                    l.UpdatedAt
                })
                .ToListAsync(ct);

            return rows.Select(r => new LegislationRecordSummaryDto(
                r.LegislationId, r.LegislationLevel, r.LegislationAmend, r.Number, r.Title, r.Language,
                r.VersionNumber, r.VersionLabel, r.RoyalAssent, r.InForceFrom, r.GazetteDate,
                r.SubjectName, r.LatestFile?.StatusCode, r.LatestFile?.StatusName,
                r.LatestFile?.OriginalFileName, r.LatestFile?.ByteCount,
                r.SectionCount, r.CreatedBy, r.CreatedByName, r.CreatedAt, r.UpdatedAt)).ToList();
        }
    }

    public sealed class GetLegislationRecordByIdQueryHandler : IRequestHandler<GetLegislationRecordByIdQuery, LegislationRecordDetailDto?>
    {
        private readonly IApplicationDbContext _context;

        public GetLegislationRecordByIdQueryHandler(IApplicationDbContext context) => _context = context;

        public async Task<LegislationRecordDetailDto?> Handle(GetLegislationRecordByIdQuery request, CancellationToken ct)
        {
            var l = await _context.LegislationRecords.AsNoTracking()
                .FirstOrDefaultAsync(x => x.LegislationId == request.LegislationId && x.DeletedAt == null, ct);
            if (l == null) return null;

            var createdByName = l.CreatedBy.HasValue
                ? await _context.Users.AsNoTracking().Where(u => u.UserId == l.CreatedBy.Value).Select(u => u.FullName).FirstOrDefaultAsync(ct)
                : null;

            var preambles = await _context.LegislationPreambles.AsNoTracking()
                .Where(p => p.LegislationId == l.LegislationId && p.DeletedAt == null)
                .OrderBy(p => p.ParaOrder)
                .Select(p => new PreambleParaDto(p.LegislationPreambleId, p.ParaOrder, p.Content ?? ""))
                .ToListAsync(ct);

            var parts = await _context.LegislationParts.AsNoTracking()
                .Where(p => p.LegislationId == l.LegislationId && p.DeletedAt == null)
                .OrderBy(p => p.PartLevel).ThenBy(p => p.PartOrder)
                .Select(p => new LegislationPartDto(p.LegislationPartId, p.ParentLegislationPartId, p.PartType, p.PartLevel, p.PartOrder, p.PartNumber, p.PartTitle))
                .ToListAsync(ct);

            var sections = await _context.LegislationSections.AsNoTracking()
                .Where(s => s.LegislationId == l.LegislationId && s.DeletedAt == null)
                .OrderBy(s => s.SectionOrder)
                .Select(s => new LegislationSectionDto(
                    s.LegislationSectionId, s.LegislationPartId, s.SectionOrder, s.SectionNo, s.SectionTitle,
                    s.Paragraphs.Where(p => p.DeletedAt == null).OrderBy(p => p.ParaOrder)
                        .Select(p => new SectionParaDto(p.SectionParaId, p.ParaOrder, p.Content ?? "")).ToList()))
                .ToListAsync(ct);

            var df = await _context.LegislationDocumentFiles.AsNoTracking()
                .Include(f => f.ExtractionStatus)
                .Where(f => f.LegislationId == l.LegislationId && f.DeletedAt == null)
                .OrderByDescending(f => f.CreatedAt)
                .FirstOrDefaultAsync(ct);

            DocumentFileDto? docFile = df == null ? null : new DocumentFileDto(
                df.LegislationDocumentFileId, df.ExtractionStatus.StatusCode, df.ExtractionStatus.DisplayName,
                df.OriginalFileName, df.StorageKey, df.MediaType, df.ByteCount,
                df.Sha256Digest != null ? Convert.ToHexString(df.Sha256Digest).ToLowerInvariant() : null,
                df.CreatedAt);

            ScannedPdfDocumentDto? scanDto = null;
            if (df != null)
            {
                var sd = await _context.ScannedPdfDocuments.AsNoTracking()
                    .Include(s => s.ExtractionStatus)
                    .Include(s => s.Pages.Where(p => p.DeletedAt == null).OrderBy(p => p.PhysicalPageNumber))
                    .FirstOrDefaultAsync(s => s.LegislationDocumentFileId == df.LegislationDocumentFileId && s.DeletedAt == null, ct);

                if (sd != null)
                {
                    scanDto = new ScannedPdfDocumentDto(
                        sd.ScannedPdfDocumentId, sd.ExtractionStatus.StatusCode, sd.PhysicalPageCount,
                        sd.OcrEngineName, sd.OcrEngineVersion, sd.HasSearchableText,
                        sd.Pages.Select(p => new ScannedPdfPageDto(p.ScannedPdfPageId, p.PhysicalPageNumber, p.ImageStorageKey, p.OcrText, p.OcrConfidence, p.RequiresManualReview)).ToList());
                }
            }

            return new LegislationRecordDetailDto(
                l.LegislationId, l.LegislationLevel, l.WebsiteList, l.LegislationType,
                l.LegislationSubject, l.LegislationCategory, l.Country, l.Language,
                l.RoyalAssent, l.TableInParliament, l.Number, l.Title,
                l.StateApplied, l.PrincipalActDfn, l.PrincipalActNo, l.PrincipalActTitle, l.InForceFrom, l.GazetteDate,
                l.LegislationAmend, l.VersionNumber, l.VersionLabel,
                l.JurisdictionId, l.FileCategoryId, l.FileTypeId, l.ActSubjectsId,
                l.CreatedBy ?? Guid.Empty, createdByName, l.CreatedAt, l.UpdatedAt,
                preambles, parts, sections, docFile, scanDto);
        }
    }

    public sealed class GenerateLegislationXmlQueryHandler : IRequestHandler<GenerateLegislationXmlQuery, string?>
    {
        private readonly IMediator _mediator;

        public GenerateLegislationXmlQueryHandler(IMediator mediator) => _mediator = mediator;

        public async Task<string?> Handle(GenerateLegislationXmlQuery request, CancellationToken ct)
        {
            var detail = await _mediator.Send(new GetLegislationRecordByIdQuery(request.LegislationId), ct);
            if (detail == null) return null;

            var prefix = string.Equals(detail.Language, "MALAY", StringComparison.OrdinalIgnoreCase) ? "MY_BM" : "MY_FS";
            var year = (detail.InForceFrom ?? detail.GazetteDate ?? detail.RoyalAssent ?? DateTime.UtcNow).Year;
            var numDigits = new string((detail.Number ?? "0").Where(c => char.IsLetterOrDigit(c)).ToArray());
            if (string.IsNullOrEmpty(numDigits)) numDigits = "0";
            var kindCode = detail.LegislationAmend
                ? (!string.IsNullOrWhiteSpace(detail.StateApplied) ? "SOB" : "AME")
                : "ACT";
            var rootName = detail.LegislationAmend && !string.IsNullOrWhiteSpace(detail.StateApplied)
                ? $"MY_{detail.StateApplied.Trim().ToUpperInvariant()}E_SOB_{year}_{numDigits}"
                : $"{prefix}_{kindCode}_{year}_{numDigits}";

            var legEl = new XElement("LEGISLATION",
                new XAttribute("LEVEL", detail.LegislationLevel),
                new XElement("WEBSITELIST", detail.WebsiteList ?? ""),
                new XElement("TYPE", detail.LegislationType ?? "ACT"),
                new XElement("SUBJECT", detail.LegislationSubject ?? ""),
                new XElement("CATEGORY", detail.LegislationCategory ?? "CLJCOM"),
                new XElement("COUNTRY", detail.Country ?? "MALAYSIA"),
                new XElement("LANGUAGE", detail.Language ?? "ENGLISH"),
                new XElement("ROYALASSENT", detail.RoyalAssent?.ToString("dd MMMM yyyy", CultureInfo.InvariantCulture) ?? ""),
                new XElement("TABLEINPARLIAMENT", detail.TableInParliament?.ToString("dd MMMM yyyy", CultureInfo.InvariantCulture) ?? ""),
                new XElement("NUMBER", detail.Number ?? ""),
                new XElement("TITLE", detail.Title ?? ""));

            if (detail.LegislationAmend)
            {
                legEl.Add(
                    new XElement("STATEAPPLIED", detail.StateApplied ?? ""),
                    new XElement("PRINCIPALACTDFN", detail.PrincipalActDfn ?? ""));
            }

            legEl.Add(
                new XElement("PRINCIPALACTNO", detail.PrincipalActNo ?? ""),
                new XElement("PRINCIPALACTTITLE", detail.PrincipalActTitle ?? ""),
                new XElement("INFORCEFROM", detail.InForceFrom?.ToString("dd MMMM yyyy", CultureInfo.InvariantCulture) ?? ""),
                new XElement("GAZETTEDATE", detail.GazetteDate?.ToString("dd MMMM yyyy", CultureInfo.InvariantCulture) ?? ""));

            if (detail.Preamble.Count > 0)
                legEl.Add(new XElement("PREAMBLE", detail.Preamble.Select(p => new XElement("p", p.Content))));

            XElement BuildSectionEl(LegislationSectionDto s)
            {
                var secEl = new XElement("SECTION",
                    new XElement("p", new XElement("b", new XElement("SNO", s.SectionNo ?? ""), new XElement("ST", s.SectionTitle ?? ""))));
                foreach (var p in s.Paragraphs)
                    secEl.Add(new XElement("p", p.Content));
                return secEl;
            }

            var partChildrenLookup = detail.Parts.ToLookup(p => p.ParentLegislationPartId);
            var secByPartLookup = detail.Sections.ToLookup(s => s.LegislationPartId);

            XElement BuildPartEl(LegislationPartDto part)
            {
                var tagName = string.IsNullOrWhiteSpace(part.PartType) ? "PART" : part.PartType.ToUpperInvariant();
                var el = new XElement(tagName);
                if (!string.IsNullOrWhiteSpace(part.PartNumber)) el.Add(new XElement("PARTNUMBER", part.PartNumber));
                if (!string.IsNullOrWhiteSpace(part.PartTitle))
                    el.Add(new XElement(tagName == "SUBPART" ? "SUBPARTTITLE" : "PARTTITLE", part.PartTitle));

                foreach (var childPart in partChildrenLookup[part.LegislationPartId].OrderBy(x => x.PartOrder))
                    el.Add(BuildPartEl(childPart));
                foreach (var sec in secByPartLookup[part.LegislationPartId].OrderBy(x => x.SectionOrder))
                    el.Add(BuildSectionEl(sec));
                return el;
            }

            foreach (var topPart in partChildrenLookup[null].OrderBy(x => x.PartOrder))
                legEl.Add(BuildPartEl(topPart));
            foreach (var topSec in secByPartLookup[null].OrderBy(x => x.SectionOrder))
                legEl.Add(BuildSectionEl(topSec));

            var doc = new XDocument(
                new XDeclaration("1.0", "UTF-8", null),
                new XComment(" This document was regenerated from PostgreSQL Legislation V2 tables via EF Core. "),
                new XElement(rootName, legEl));

            return $"{doc.Declaration}\n{doc.ToString(SaveOptions.None)}";
        }
    }

    public sealed class GetStoredLegislationPdfQueryHandler : IRequestHandler<GetStoredLegislationPdfQuery, (byte[] Bytes, string FileName)?>
    {
        private readonly IApplicationDbContext _context;
        private readonly string _storageRoot;

        public GetStoredLegislationPdfQueryHandler(IApplicationDbContext context, IConfiguration configuration)
        {
            _context = context;
            var outputDir = configuration["OcrSettings:OutputDirectory"] ?? Path.Combine(AppContext.BaseDirectory, "Output");
            _storageRoot = Path.Combine(outputDir, "legislation_pdfs");
        }

        public async Task<(byte[] Bytes, string FileName)?> Handle(GetStoredLegislationPdfQuery request, CancellationToken ct)
        {
            var df = await _context.LegislationDocumentFiles.AsNoTracking()
                .Where(f => f.LegislationId == request.LegislationId && f.DeletedAt == null)
                .OrderByDescending(f => f.CreatedAt)
                .Select(f => new { f.OriginalFileName, f.StorageKey })
                .FirstOrDefaultAsync(ct);

            if (df == null) return null;
            var diskPath = Path.Combine(_storageRoot, df.StorageKey.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(diskPath)) return null;
            return (await File.ReadAllBytesAsync(diskPath, ct), df.OriginalFileName);
        }
    }

    public sealed class GetUserDashboardQueryHandler : IRequestHandler<GetUserDashboardQuery, UserDashboardDto>
    {
        private readonly IApplicationDbContext _context;
        private readonly IMediator _mediator;

        public GetUserDashboardQueryHandler(IApplicationDbContext context, IMediator mediator)
        {
            _context = context;
            _mediator = mediator;
        }

        public async Task<UserDashboardDto> Handle(GetUserDashboardQuery req, CancellationToken ct)
        {
            var statuses = await _context.ExtractionStatuses.AsNoTracking()
                .Where(s => s.DeletedAt == null && s.Active)
                .OrderBy(s => s.DisplayOrder)
                .ToListAsync(ct);

            var myActIds = _context.LegislationRecords.AsNoTracking()
                .Where(l => l.DeletedAt == null && l.Active && l.CreatedBy == req.CurrentUserId)
                .Select(l => l.LegislationId);

            var myTotalActs = await myActIds.CountAsync(ct);
            var myTotalSections = await _context.LegislationSections.AsNoTracking()
                .CountAsync(s => s.DeletedAt == null && myActIds.Contains(s.LegislationId), ct);
            var myTotalFiles = await _context.LegislationDocumentFiles.AsNoTracking()
                .CountAsync(f => f.DeletedAt == null && myActIds.Contains(f.LegislationId), ct);

            var myStatusCounts = await _context.LegislationDocumentFiles.AsNoTracking()
                .Where(f => f.DeletedAt == null && myActIds.Contains(f.LegislationId))
                .GroupBy(f => f.ExtractionStatusId)
                .Select(g => new { StatusId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.StatusId, x => x.Count, ct);

            var myStatusBreakdown = statuses
                .Select(s => new DashboardStatusCountDto(s.StatusCode, s.DisplayName, myStatusCounts.GetValueOrDefault(s.ExtractionStatusId, 0)))
                .ToList();

            var myRecent = await _mediator.Send(new SearchLegislationRecordsQuery(new LegislationRecordFilter { CreatedBy = req.CurrentUserId, Limit = 15 }), ct);
            int myPublished = myStatusBreakdown.FirstOrDefault(s => s.StatusCode == "PUBLISHED")?.Count ?? 0;
            int myNeedsReview = myStatusBreakdown.FirstOrDefault(s => s.StatusCode == "NEEDS_REVIEW")?.Count ?? 0;

            var mySubQuery = _context.SubsidiaryLegislations.AsNoTracking()
                .Where(s => s.DeletedAt == null && s.Active && s.CreatedBy == req.CurrentUserId);
            int myPuaCount = await mySubQuery.CountAsync(s => s.PuKind == "PUA", ct);
            int myPubCount = await mySubQuery.CountAsync(s => s.PuKind == "PUB", ct);
            var mySubRecent = await _mediator.Send(new SearchSubsidiaryRecordsQuery(new SubsidiaryFilter { CreatedBy = req.CurrentUserId, Limit = 10 }), ct);

            var myCaseLawQuery = _context.CaseJudgments.AsNoTracking()
                .Where(c => c.DeletedAt == null && c.Active && c.CreatedBy == req.CurrentUserId);
            int myCaseLawCount = await myCaseLawQuery.CountAsync(ct);
            var myCaseRecent = await _mediator.Send(new SearchCaseJudgmentsQuery(new CaseLawFilter { CreatedBy = req.CurrentUserId, Limit = 10 }), ct);

            int sysActs = myTotalActs, sysSections = myTotalSections, sysFiles = myTotalFiles;
            int sysPuaCount = myPuaCount, sysPubCount = myPubCount;
            int sysCaseLawCount = myCaseLawCount;
            var sysBreakdown = new List<DashboardStatusCountDto>();
            var userActivities = new List<DashboardUserActivityDto>();
            var sysRecent = new List<LegislationRecordSummaryDto>();
            var sysSubRecent = new List<SubsidiarySummaryDto>();
            var sysCaseRecent = new List<CaseJudgmentSummaryDto>();

            if (req.CanViewAllUsers)
            {
                var allActIds = _context.LegislationRecords.AsNoTracking()
                    .Where(l => l.DeletedAt == null && l.Active)
                    .Select(l => l.LegislationId);

                sysActs = await allActIds.CountAsync(ct);
                sysSections = await _context.LegislationSections.AsNoTracking()
                    .CountAsync(s => s.DeletedAt == null && allActIds.Contains(s.LegislationId), ct);
                sysFiles = await _context.LegislationDocumentFiles.AsNoTracking()
                    .CountAsync(f => f.DeletedAt == null && allActIds.Contains(f.LegislationId), ct);

                var allSubQuery = _context.SubsidiaryLegislations.AsNoTracking()
                    .Where(s => s.DeletedAt == null && s.Active);
                sysPuaCount = await allSubQuery.CountAsync(s => s.PuKind == "PUA", ct);
                sysPubCount = await allSubQuery.CountAsync(s => s.PuKind == "PUB", ct);

                var sysStatusCounts = await _context.LegislationDocumentFiles.AsNoTracking()
                    .Where(f => f.DeletedAt == null && allActIds.Contains(f.LegislationId))
                    .GroupBy(f => f.ExtractionStatusId)
                    .Select(g => new { StatusId = g.Key, Count = g.Count() })
                    .ToDictionaryAsync(x => x.StatusId, x => x.Count, ct);

                sysBreakdown = statuses
                    .Select(s => new DashboardStatusCountDto(s.StatusCode, s.DisplayName, sysStatusCounts.GetValueOrDefault(s.ExtractionStatusId, 0)))
                    .ToList();

                var users = await _context.Users.AsNoTracking()
                    .Include(u => u.Role)
                    .Select(u => new
                    {
                        u.UserId,
                        u.FullName,
                        u.Email,
                        RoleName = u.Role != null ? u.Role.RoleName : "User",
                        ActCount = _context.LegislationRecords.Count(l => l.CreatedBy == u.UserId && l.DeletedAt == null && l.Active),
                        SectionCount = _context.LegislationSections.Count(s => s.DeletedAt == null && s.Legislation.CreatedBy == u.UserId && s.Legislation.DeletedAt == null && s.Legislation.Active),
                        SubsidiaryCount = _context.SubsidiaryLegislations.Count(s => s.CreatedBy == u.UserId && s.DeletedAt == null && s.Active),
                        LastUploadAt = _context.LegislationRecords
                            .Where(l => l.CreatedBy == u.UserId && l.DeletedAt == null && l.Active)
                            .Max(l => (DateTime?)l.CreatedAt)
                    })
                    .OrderByDescending(u => u.ActCount + u.SubsidiaryCount).ThenBy(u => u.FullName)
                    .ToListAsync(ct);

                userActivities = users
                    .Select(u => new DashboardUserActivityDto(u.UserId, u.FullName, u.Email, u.RoleName, u.ActCount, u.SectionCount, u.SubsidiaryCount, u.LastUploadAt))
                    .ToList();

                sysRecent = await _mediator.Send(new SearchLegislationRecordsQuery(new LegislationRecordFilter { Limit = 15 }), ct);
                sysSubRecent = await _mediator.Send(new SearchSubsidiaryRecordsQuery(new SubsidiaryFilter { Limit = 10 }), ct);
                sysCaseLawCount = await _context.CaseJudgments.AsNoTracking().CountAsync(c => c.DeletedAt == null && c.Active, ct);
                sysCaseRecent = await _mediator.Send(new SearchCaseJudgmentsQuery(new CaseLawFilter { Limit = 10 }), ct);
            }

            return new UserDashboardDto(
                req.CurrentUserId, req.CurrentUserName, req.CurrentUserRole, req.CanViewAllUsers,
                myTotalActs, myTotalSections, myTotalFiles, myPublished, myNeedsReview,
                myStatusBreakdown, myRecent,
                sysActs, sysSections, sysFiles, sysBreakdown, userActivities, sysRecent,
                myPuaCount, myPubCount, mySubRecent, sysPuaCount, sysPubCount, sysSubRecent,
                myCaseLawCount, myCaseRecent, sysCaseLawCount, sysCaseRecent);
        }
    }

    public sealed class GetMySectionsQueryHandler : IRequestHandler<GetMySectionsQuery, List<MySectionSummaryDto>>
    {
        private readonly IApplicationDbContext _context;

        public GetMySectionsQueryHandler(IApplicationDbContext context) => _context = context;

        public async Task<List<MySectionSummaryDto>> Handle(GetMySectionsQuery req, CancellationToken ct)
        {
            var query = _context.LegislationSections.AsNoTracking()
                .Where(s => s.DeletedAt == null && s.Legislation.DeletedAt == null && s.Legislation.Active
                            && s.Legislation.CreatedBy == req.CurrentUserId);

            if (!string.IsNullOrWhiteSpace(req.Query))
            {
                var qLower = req.Query.Trim().ToLowerInvariant();
                query = query.Where(s =>
                    (s.SectionNo != null && s.SectionNo.ToLower().Contains(qLower)) ||
                    (s.SectionTitle != null && s.SectionTitle.ToLower().Contains(qLower)) ||
                    (s.Legislation.Number != null && s.Legislation.Number.ToLower().Contains(qLower)) ||
                    (s.Legislation.Title != null && s.Legislation.Title.ToLower().Contains(qLower)));
            }

            var limit = Math.Clamp(req.Limit, 1, 500);

            return await query
                .OrderByDescending(s => s.Legislation.UpdatedAt)
                .ThenBy(s => s.SectionOrder)
                .Take(limit)
                .Select(s => new MySectionSummaryDto(
                    s.LegislationSectionId,
                    s.LegislationId,
                    s.Legislation.Number,
                    s.Legislation.Title,
                    s.Part != null ? (s.Part.PartNumber ?? s.Part.PartTitle ?? s.Part.PartType) : null,
                    s.SectionOrder,
                    s.SectionNo,
                    s.SectionTitle,
                    s.Paragraphs.Count(p => p.DeletedAt == null),
                    s.UpdatedAt))
                .ToListAsync(ct);
        }
    }
}
