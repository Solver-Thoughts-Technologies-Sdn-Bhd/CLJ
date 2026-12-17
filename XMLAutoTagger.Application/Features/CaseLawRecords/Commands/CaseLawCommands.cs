using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using MediatR;
using Microsoft.EntityFrameworkCore;
using XMLAutoTagger.Application.Features.LegalPdf.DTOs;
using XMLAutoTagger.Domain.Entities.CaseLaw;
using XMLAutoTagger.Domain.Interfaces;

namespace XMLAutoTagger.Application.Features.CaseLawRecords.Commands
{
    public sealed record SaveCaseLawFromConversionCommand(SaveCaseLawFromConversionRequest Request) : IRequest<SaveCaseLawResult>;
    public sealed record UpdateCaseJudgmentMetadataCommand(Guid CaseJudgmentId, UpdateCaseJudgmentMetadataRequest Request) : IRequest<bool>;
    public sealed record DeleteCaseJudgmentCommand(Guid CaseJudgmentId, Guid DeletedBy) : IRequest<bool>;

    public sealed class SaveCaseLawFromConversionCommandHandler : IRequestHandler<SaveCaseLawFromConversionCommand, SaveCaseLawResult>
    {
        private readonly IApplicationDbContext _context;

        public SaveCaseLawFromConversionCommandHandler(IApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<SaveCaseLawResult> Handle(SaveCaseLawFromConversionCommand cmd, CancellationToken ct)
        {
            var req = cmd.Request;
            var meta = req.Metadata ?? new LegalMetadataDto();
            var userId = req.UserId == Guid.Empty ? Guid.Parse("00000000-0000-0000-0000-000000000001") : req.UserId;
            var now = DateTime.UtcNow;

            string pubType = (req.PublicationType
                ?? meta.Classification?.PublicationType
                ?? "CLJU").Trim().ToUpperInvariant();
            if (pubType is not ("CLJU" or "ILRU" or "SMCU" or "OTHER"))
                pubType = "CLJU";

            bool isMalay = (meta.Language ?? "").Contains("MALAY", StringComparison.OrdinalIgnoreCase)
                        || (meta.Language ?? "").Equals("ms", StringComparison.OrdinalIgnoreCase);
            string langCode = isMalay ? "MS" : "EN";

            var jurisdiction = await _context.Jurisdictions.AsNoTracking()
                .FirstOrDefaultAsync(j => j.DeletedAt == null && j.Active && j.JurisdictionCode == "FEDERAL", ct)
                ?? await _context.Jurisdictions.AsNoTracking().FirstAsync(j => j.DeletedAt == null, ct);

            var language = await _context.CaseLanguages.AsNoTracking()
                .FirstOrDefaultAsync(l => l.DeletedAt == null && l.LanguageCode == langCode, ct)
                ?? await _context.CaseLanguages.AsNoTracking().FirstAsync(l => l.DeletedAt == null, ct);

            var status = await _context.CaseStatuses.AsNoTracking()
                .FirstOrDefaultAsync(s => s.DeletedAt == null && s.CaseStatusCode == "IMPORTED", ct)
                ?? await _context.CaseStatuses.AsNoTracking().FirstAsync(s => s.DeletedAt == null, ct);

            var extractionStatus = await _context.ExtractionStatuses.AsNoTracking()
                .FirstOrDefaultAsync(s => s.DeletedAt == null && s.StatusCode == "EXTRACTED", ct)
                ?? await _context.ExtractionStatuses.AsNoTracking().FirstAsync(s => s.DeletedAt == null, ct);

            // Upsert Court in caselawlookup.courts
            Guid? courtLookupId = null;
            string courtRaw = string.IsNullOrWhiteSpace(meta.Court) ? (meta.Classification?.CourtId ?? "UNKNOWN COURT") : meta.Court.Trim();
            string courtCode = Regex.Replace(courtRaw.ToUpperInvariant(), @"[^A-Z0-9]+", "_").Trim('_');
            if (courtCode.Length > 60) courtCode = courtCode[..60];
            if (!string.IsNullOrWhiteSpace(courtCode))
            {
                var existingCourt = await _context.CaseCourts
                    .FirstOrDefaultAsync(c => c.DeletedAt == null && c.CourtCode == courtCode, ct);
                if (existingCourt == null)
                {
                    existingCourt = new CaseCourt
                    {
                        CourtId = Guid.NewGuid(),
                        CourtCode = courtCode,
                        CourtName = courtRaw,
                        LanguageId = language.LanguageId,
                        Active = true,
                        CreatedAt = now,
                        CreatedBy = userId,
                        UpdatedAt = now,
                        UpdatedBy = userId
                    };
                    _context.CaseCourts.Add(existingCourt);
                }
                courtLookupId = existingCourt.CourtId;
            }

            DateOnly? parsedDate = null;
            if (DateOnly.TryParse(meta.JudgmentDate, out var dt))
                parsedDate = dt;

            var caseEntity = new CaseRecord
            {
                CaseId = Guid.NewGuid(),
                JurisdictionId = jurisdiction.JurisdictionId,
                LanguageId = language.LanguageId,
                CaseStatusId = status.CaseStatusId,
                PublicationType = pubType,
                JudgementDate = parsedDate,
                Active = true,
                CreatedAt = now,
                CreatedBy = userId,
                UpdatedAt = now,
                UpdatedBy = userId
            };
            _context.CaseRecords.Add(caseEntity);

            string docId = string.IsNullOrWhiteSpace(meta.DocumentId) ? Path.GetFileNameWithoutExtension(req.OriginalFileName) : meta.DocumentId.Trim();
            string caseNum = string.IsNullOrWhiteSpace(meta.CaseNumber) ? docId : meta.CaseNumber.Trim();
            string caseNumDisplay = string.IsNullOrWhiteSpace(meta.CaseNumberDisplay) ? caseNum : meta.CaseNumberDisplay.Trim();

            // Persist source PDF on disk
            string? pdfStoragePath = null;
            if (req.PdfBytes.Length > 0)
            {
                var folder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Output", "caselaw_pdfs", now.ToString("yyyyMMdd"));
                Directory.CreateDirectory(folder);
                var safeFile = $"{Guid.NewGuid():N}_{Path.GetFileName(req.OriginalFileName)}";
                pdfStoragePath = Path.Combine(folder, safeFile);
                await File.WriteAllBytesAsync(pdfStoragePath, req.PdfBytes, ct);
            }

            var variant = new CaseLanguageVariant
            {
                CaseLanguageVariantId = Guid.NewGuid(),
                CaseId = caseEntity.CaseId,
                LanguageId = language.LanguageId,
                CourtId = courtLookupId,
                CitationNumber = docId,
                CitationText = meta.Title,
                AwardNumber = pubType == "ILRU" ? caseNum : null,
                PdfPath = pdfStoragePath,
                XmlLanguageLabel = isMalay ? "MALAYSIAN" : "ENGLISH",
                XmlCategoryRaw = pubType,
                Country = string.IsNullOrWhiteSpace(meta.Country) ? "MALAYSIA" : meta.Country,
                JudgementDateRaw = meta.JudgmentDate,
                DocumentReference = docId,
                CaseNumberRaw = caseNumDisplay,
                CaseNumberValue = caseNum,
                CaseNumberDisplay = caseNumDisplay,
                CourtRawText = courtRaw,
                CourtNormalizedText = courtRaw,
                CounselText = meta.Counsel,
                SourceTimestamp = now,
                IsPrimary = true,
                Active = true,
                CreatedAt = now,
                CreatedBy = userId,
                UpdatedAt = now,
                UpdatedBy = userId
            };
            _context.CaseLanguageVariants.Add(variant);

            // Parties + Title
            var partyRolesCache = await _context.CasePartyRoles
                .Where(r => r.DeletedAt == null)
                .ToListAsync(ct);

            var createdParties = new List<CaseParty>();
            int partyOrder = 1;
            var roleSeq = new Dictionary<Guid, int>();

            foreach (var p in meta.Parties ?? new List<LegalPartyDto>())
            {
                string roleRaw = string.IsNullOrWhiteSpace(p.Role) ? "PARTY" : p.Role.Trim().ToUpperInvariant();
                string roleCode = Regex.Replace(roleRaw, @"[^A-Z0-9]+", "_").Trim('_');
                if (string.IsNullOrEmpty(roleCode)) roleCode = "PARTY";

                var roleEntity = partyRolesCache.FirstOrDefault(r =>
                    r.PartyRoleCode.Equals(roleCode, StringComparison.OrdinalIgnoreCase) ||
                    r.PartyRoleName.Equals(roleRaw, StringComparison.OrdinalIgnoreCase) ||
                    (!string.IsNullOrEmpty(r.PartyRoleNameMs) && r.PartyRoleNameMs.Equals(roleRaw, StringComparison.OrdinalIgnoreCase)));

                if (roleEntity == null)
                {
                    roleEntity = new CasePartyRole
                    {
                        PartyRoleId = Guid.NewGuid(),
                        PartyRoleCode = roleCode,
                        PartyRoleName = roleRaw,
                        Active = true,
                        CreatedAt = now,
                        CreatedBy = userId,
                        UpdatedAt = now,
                        UpdatedBy = userId
                    };
                    _context.CasePartyRoles.Add(roleEntity);
                    partyRolesCache.Add(roleEntity);
                }

                roleSeq.TryGetValue(roleEntity.PartyRoleId, out int seq);
                seq++;
                roleSeq[roleEntity.PartyRoleId] = seq;

                var cp = new CaseParty
                {
                    CasePartyId = Guid.NewGuid(),
                    CaseLanguageVariantId = variant.CaseLanguageVariantId,
                    PartyRoleId = roleEntity.PartyRoleId,
                    PartyRoleRawText = roleRaw,
                    PartyName = p.Name?.Trim() ?? string.Empty,
                    PartyOrder = partyOrder++,
                    RoleSequence = seq,
                    RegistrationLabelText = p.RegistrationLabel,
                    RegistrationNoText = p.CompanyNumber,
                    Active = true,
                    CreatedAt = now,
                    CreatedBy = userId,
                    UpdatedAt = now,
                    UpdatedBy = userId
                };
                _context.CaseParties.Add(cp);
                createdParties.Add(cp);
            }

            if (createdParties.Count >= 2)
            {
                var lead = createdParties[0];
                var opposing = createdParties.FirstOrDefault(x => x.PartyRoleId != lead.PartyRoleId) ?? createdParties[1];
                int oppCount = Math.Max(1, createdParties.Count(x => x.PartyRoleId == opposing.PartyRoleId));
                _context.CaseTitles.Add(new CaseTitle
                {
                    CaseTitleId = Guid.NewGuid(),
                    CaseLanguageVariantId = variant.CaseLanguageVariantId,
                    TitleText = string.IsNullOrWhiteSpace(meta.Title) ? $"{lead.PartyName} v. {opposing.PartyName}" : meta.Title!,
                    XmlTitleText = meta.Title,
                    TitleConnector = isMalay ? "lwn." : "v.",
                    AnorSuffixText = oppCount > 1 ? (isMalay ? "& YANG LAIN" : "& ANOR") : null,
                    LeadCasePartyId = lead.CasePartyId,
                    OpposingCasePartyId = opposing.CasePartyId,
                    OpposingPartyCount = oppCount,
                    AnorApplied = oppCount > 1,
                    Active = true,
                    CreatedAt = now,
                    CreatedBy = userId,
                    UpdatedAt = now,
                    UpdatedBy = userId
                });
            }

            // Judge lookup + link
            if (!string.IsNullOrWhiteSpace(meta.Judge))
            {
                string judgeRaw = meta.Judge.Trim();
                string judgeClean = Regex.Replace(judgeRaw, @"\s+(?:JC|PK|J|H|Chairman|Pengerusi)\s*$", "", RegexOptions.IgnoreCase).Trim();
                if (string.IsNullOrWhiteSpace(judgeClean)) judgeClean = judgeRaw;

                var judgeLookup = await _context.CaseJudgeLookups
                    .FirstOrDefaultAsync(j => j.DeletedAt == null && j.JudgeName == judgeClean, ct);
                if (judgeLookup == null)
                {
                    judgeLookup = new CaseJudgeLookup
                    {
                        JudgeId = Guid.NewGuid(),
                        JudgeName = judgeClean,
                        Active = true,
                        CreatedAt = now,
                        CreatedBy = userId,
                        UpdatedAt = now,
                        UpdatedBy = userId
                    };
                    _context.CaseJudgeLookups.Add(judgeLookup);
                }

                string desCode = pubType == "ILRU" ? "CHAIRMAN"
                    : Regex.IsMatch(judgeRaw, @"\b(JC|PK)\b", RegexOptions.IgnoreCase) ? "JUDICIAL_COMMISSIONER"
                    : "JUDGE";

                var desig = await _context.JudgeDesignations.AsNoTracking()
                    .FirstOrDefaultAsync(d => d.DeletedAt == null && d.JudgeDesignationCode == desCode, ct)
                    ?? await _context.JudgeDesignations.AsNoTracking().FirstAsync(d => d.DeletedAt == null, ct);

                _context.CaseJudgeLinks.Add(new CaseJudgeLink
                {
                    CaseJudgeId = Guid.NewGuid(),
                    CaseLanguageVariantId = variant.CaseLanguageVariantId,
                    JudgeId = judgeLookup.JudgeId,
                    JudgeDesignationId = desig.JudgeDesignationId,
                    JudgeRawText = judgeRaw,
                    JudgeSuffixText = isMalay ? desig.SuffixMs : desig.SuffixEn,
                    JudgeOrder = 1,
                    Active = true,
                    CreatedAt = now,
                    CreatedBy = userId,
                    UpdatedAt = now,
                    UpdatedBy = userId
                });
            }

            // Paragraphs
            int paraOrder = 1;
            foreach (var s in meta.Structures ?? new List<LegalStructureDto>())
            {
                if (string.IsNullOrWhiteSpace(s.Name) && string.IsNullOrWhiteSpace(s.Number))
                    continue;

                _context.CaseParagraphs.Add(new CaseParagraph
                {
                    CaseParagraphId = Guid.NewGuid(),
                    CaseLanguageVariantId = variant.CaseLanguageVariantId,
                    ParagraphOrder = paraOrder++,
                    ParagraphNo = s.Number,
                    ElementType = string.IsNullOrWhiteSpace(s.Type) ? "P" : s.Type.ToUpperInvariant(),
                    Content = string.IsNullOrWhiteSpace(s.Name) ? s.Number : s.Name,
                    Active = true,
                    CreatedAt = now,
                    CreatedBy = userId,
                    UpdatedAt = now,
                    UpdatedBy = userId
                });
            }

            // Extracted Tables
            int tableOrder = 0;
            string? combinedTableXml = !string.IsNullOrWhiteSpace(req.PageTablesXml) ? req.PageTablesXml : req.TablesXml;
            if (!string.IsNullOrWhiteSpace(combinedTableXml))
            {
                try
                {
                    var xdoc = XDocument.Parse(combinedTableXml);
                    foreach (var tbl in xdoc.Descendants("table"))
                    {
                        tableOrder++;
                        int rows = tbl.Descendants("tr").Count();
                        int cols = tbl.Descendants("tr").Select(r => r.Elements().Count()).DefaultIfEmpty(0).Max();
                        _context.CaseExtractedTables.Add(new CaseExtractedTable
                        {
                            CaseExtractedTableId = Guid.NewGuid(),
                            CaseLanguageVariantId = variant.CaseLanguageVariantId,
                            PageNumber = 1,
                            TableOrder = tableOrder,
                            TableHtml = tbl.ToString(SaveOptions.DisableFormatting),
                            RowCount = rows,
                            ColCount = cols,
                            Active = true,
                            CreatedAt = now,
                            CreatedBy = userId,
                            UpdatedAt = now,
                            UpdatedBy = userId
                        });
                    }
                }
                catch
                {
                    // Ignore malformed table XML fragment; raw XML is still stored on CaseDocumentFile
                }
            }

            // Document File (PDF + XML)
            var docFile = new CaseDocumentFile
            {
                CaseDocumentFileId = Guid.NewGuid(),
                CaseLanguageVariantId = variant.CaseLanguageVariantId,
                ExtractionStatusId = extractionStatus.ExtractionStatusId,
                OriginalFileName = req.OriginalFileName,
                PdfStoragePath = pdfStoragePath,
                XmlFileName = $"{docId}.xml",
                XmlContent = req.XmlContent,
                ByteCount = req.PdfBytes.LongLength,
                Active = true,
                CreatedAt = now,
                CreatedBy = userId,
                UpdatedAt = now,
                UpdatedBy = userId
            };
            _context.CaseDocumentFiles.Add(docFile);

            await _context.SaveChangesAsync(ct);

            return new SaveCaseLawResult(
                caseEntity.CaseId,
                docFile.CaseDocumentFileId,
                pubType,
                1,
                pdfStoragePath ?? string.Empty,
                docId,
                meta.Title ?? docId,
                createdParties.Count,
                paraOrder - 1,
                tableOrder);
        }
    }

    public sealed class UpdateCaseJudgmentMetadataCommandHandler : IRequestHandler<UpdateCaseJudgmentMetadataCommand, bool>
    {
        private readonly IApplicationDbContext _context;

        public UpdateCaseJudgmentMetadataCommandHandler(IApplicationDbContext context) => _context = context;

        public async Task<bool> Handle(UpdateCaseJudgmentMetadataCommand cmd, CancellationToken ct)
        {
            var variant = await _context.CaseLanguageVariants
                .Include(v => v.Title)
                .FirstOrDefaultAsync(v => v.CaseId == cmd.CaseJudgmentId && v.DeletedAt == null && v.IsPrimary, ct);
            if (variant == null) return false;

            var r = cmd.Request;
            if (!string.IsNullOrWhiteSpace(r.DocumentId)) variant.DocumentReference = r.DocumentId.Trim();
            if (!string.IsNullOrWhiteSpace(r.CaseNumber)) variant.CaseNumberValue = r.CaseNumber.Trim();
            if (!string.IsNullOrWhiteSpace(r.CaseNumberDisplay)) variant.CaseNumberDisplay = r.CaseNumberDisplay.Trim();
            if (!string.IsNullOrWhiteSpace(r.Court)) variant.CourtNormalizedText = r.Court.Trim();
            if (!string.IsNullOrWhiteSpace(r.JudgmentDate)) variant.JudgementDateRaw = r.JudgmentDate.Trim();
            if (r.Counsel != null) variant.CounselText = r.Counsel;
            if (!string.IsNullOrWhiteSpace(r.Title))
            {
                variant.CitationText = r.Title.Trim();
                if (variant.Title != null)
                {
                    variant.Title.TitleText = r.Title.Trim();
                    variant.Title.UpdatedAt = DateTime.UtcNow;
                }
            }

            variant.UpdatedAt = DateTime.UtcNow;
            variant.UpdatedBy = r.UpdatedBy;
            await _context.SaveChangesAsync(ct);
            return true;
        }
    }

    public sealed class DeleteCaseJudgmentCommandHandler : IRequestHandler<DeleteCaseJudgmentCommand, bool>
    {
        private readonly IApplicationDbContext _context;

        public DeleteCaseJudgmentCommandHandler(IApplicationDbContext context) => _context = context;

        public async Task<bool> Handle(DeleteCaseJudgmentCommand cmd, CancellationToken ct)
        {
            var entity = await _context.CaseRecords
                .FirstOrDefaultAsync(c => c.CaseId == cmd.CaseJudgmentId && c.DeletedAt == null, ct);
            if (entity == null) return false;

            entity.Active = false;
            entity.DeletedAt = DateTime.UtcNow;
            entity.UpdatedAt = DateTime.UtcNow;
            entity.UpdatedBy = cmd.DeletedBy;
            await _context.SaveChangesAsync(ct);
            return true;
        }
    }
}
