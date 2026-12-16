using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using XMLAutoTagger.Domain.Entities.CaseLaw;
using XMLAutoTagger.Domain.Interfaces;

namespace XMLAutoTagger.Application.Features.CaseLawRecords.Commands
{
    public sealed record SaveCaseLawFromConversionCommand(SaveCaseLawFromConversionRequest Request) : IRequest<SaveCaseLawResult>;
    public sealed record UpdateCaseJudgmentMetadataCommand(Guid Id, UpdateCaseJudgmentMetadataRequest Request) : IRequest<bool>;
    public sealed record DeleteCaseJudgmentCommand(Guid Id, Guid DeletedBy) : IRequest<bool>;

    public sealed class SaveCaseLawFromConversionCommandHandler : IRequestHandler<SaveCaseLawFromConversionCommand, SaveCaseLawResult>
    {
        private static readonly Guid SystemUserFallback = Guid.Parse("00000000-0000-0000-0000-000000000001");
        private readonly IApplicationDbContext _context;
        private readonly string _storageRoot;

        public SaveCaseLawFromConversionCommandHandler(IApplicationDbContext context, IConfiguration configuration)
        {
            _context = context;
            var outputDir = configuration["OcrSettings:OutputDirectory"] ?? Path.Combine(AppContext.BaseDirectory, "Output");
            _storageRoot = Path.Combine(outputDir, "caselaw_pdfs");
            Directory.CreateDirectory(_storageRoot);
        }

        public async Task<SaveCaseLawResult> Handle(SaveCaseLawFromConversionCommand cmd, CancellationToken ct)
        {
            var req = cmd.Request;
            var meta = req.Metadata;
            var uid = req.UserId == Guid.Empty ? SystemUserFallback : req.UserId;

            var pubType = ResolvePublicationType(req.PublicationType, meta.DocumentId, req.OriginalFileName);
            var docId = !string.IsNullOrWhiteSpace(meta.DocumentId)
                ? meta.DocumentId.Trim()
                : Path.GetFileNameWithoutExtension(req.OriginalFileName);
            var title = !string.IsNullOrWhiteSpace(meta.Title) ? meta.Title.Trim() : docId;
            var language = string.IsNullOrWhiteSpace(meta.Language) ? "ENGLISH" : meta.Language.Trim().ToUpperInvariant();

            var lookupType = await _context.FileTypes.AsNoTracking()
                .Include(t => t.FileCategory).ThenInclude(c => c.Jurisdiction)
                .FirstOrDefaultAsync(t =>
                    t.DeletedAt == null && t.TypeCode == pubType &&
                    t.FileCategory.DeletedAt == null && t.FileCategory.CategoryCode == "CASES" &&
                    t.FileCategory.Jurisdiction.DeletedAt == null && t.FileCategory.Jurisdiction.JurisdictionCode == "FEDERAL", ct);

            var needsReview = req.IsScanned || (meta.Classification?.NeedsReview ?? false);
            var targetStatusCode = needsReview ? "NEEDS_REVIEW" : "EXTRACTED";
            var status = await _context.ExtractionStatuses.AsNoTracking()
                .FirstOrDefaultAsync(s => s.StatusCode == targetStatusCode && s.DeletedAt == null, ct)
                ?? throw new InvalidOperationException($"Missing extraction_status '{targetStatusCode}'.");

            var maxVer = await _context.CaseJudgments.AsNoTracking()
                .Where(j => j.DeletedAt == null &&
                            j.PublicationType == pubType &&
                            (j.DocumentId ?? "").ToLower() == docId.ToLower() &&
                            (j.Language ?? "").ToLower() == language.ToLower())
                .Select(j => (int?)j.VersionNumber)
                .MaxAsync(ct) ?? 0;

            var nextVersion = maxVer + 1;
            var versionLabel = $"v{nextVersion} ({DateTime.UtcNow:yyyy-MM-dd})";
            var now = DateTime.UtcNow;
            var judgmentId = Guid.NewGuid();

            var judgment = new CaseJudgment
            {
                CaseJudgmentId = judgmentId,
                PublicationType = pubType,
                CourtId = meta.Classification?.CourtId,
                DetectedCourtId = meta.Classification?.DetectedCourtId,
                TrialType = meta.Classification?.TrialType,
                ClassificationSource = meta.Classification?.Source ?? "AUTO",
                NeedsReview = needsReview,
                DocumentId = docId,
                CaseNumber = meta.CaseNumber,
                CaseNumberDisplay = meta.CaseNumberDisplay,
                CaseNumberLabel = meta.CaseNumberLabel,
                Title = title,
                Court = meta.Court,
                Country = string.IsNullOrWhiteSpace(meta.Country) ? "MALAYSIA" : meta.Country,
                Judge = meta.Judge,
                JudgmentDate = meta.JudgmentDate,
                Counsel = meta.Counsel,
                ActNumber = meta.ActNumber,
                Language = language,
                HeaderLanguage = meta.HeaderLanguage,
                CounselLanguage = meta.CounselLanguage,
                LanguageOverridden = meta.LanguageOverridden,
                IsMixedLanguage = meta.Detection?.IsMixed ?? false,
                DetectionConfidence = meta.Detection != null ? (decimal)Math.Clamp(meta.Detection.Confidence, 0, 1) : null,
                PageCount = req.PageCount,
                ExtractedTableCount = meta.ExtractedTableCount,
                VersionNumber = nextVersion,
                VersionLabel = versionLabel,
                JurisdictionId = lookupType?.FileCategory?.JurisdictionId,
                FileCategoryId = lookupType?.FileCategoryId,
                FileTypeId = lookupType?.FileTypeId,
                Active = true,
                CreatedAt = now,
                CreatedBy = uid,
                UpdatedAt = now,
                UpdatedBy = uid
            };
            _context.CaseJudgments.Add(judgment);

            int partyOrder = 1;
            foreach (var p in meta.Parties ?? new())
            {
                if (string.IsNullOrWhiteSpace(p.Name)) continue;
                _context.CaseParties.Add(new CaseParty
                {
                    CasePartyId = Guid.NewGuid(),
                    CaseJudgmentId = judgmentId,
                    PartyOrder = partyOrder++,
                    PartyName = p.Name.Trim(),
                    PartyRole = p.Role,
                    CompanyNumber = p.CompanyNumber,
                    RegistrationLabel = p.RegistrationLabel,
                    Details = p.Details,
                    Active = true,
                    CreatedAt = now,
                    CreatedBy = uid,
                    UpdatedAt = now,
                    UpdatedBy = uid
                });
            }

            int structOrder = 1;
            foreach (var s in meta.Structures ?? new())
            {
                _context.CaseStructures.Add(new CaseStructure
                {
                    CaseStructureId = Guid.NewGuid(),
                    CaseJudgmentId = judgmentId,
                    StructureOrder = structOrder++,
                    StructureType = string.IsNullOrWhiteSpace(s.Type) ? "HEADING" : s.Type.Trim().ToUpperInvariant(),
                    StructureNumber = s.Number,
                    HeadingText = s.Name,
                    PageNumber = s.Page > 0 ? s.Page : null,
                    Active = true,
                    CreatedAt = now,
                    CreatedBy = uid,
                    UpdatedAt = now,
                    UpdatedBy = uid
                });
            }

            if (structOrder == 1 && !string.IsNullOrWhiteSpace(req.XmlContent))
            {
                try
                {
                    var xdoc = XDocument.Parse(req.XmlContent);
                    var paras = xdoc.Descendants().Where(e => e.Name.LocalName.Equals("p", StringComparison.OrdinalIgnoreCase)).Take(500);
                    foreach (var p in paras)
                    {
                        var text = p.Value?.Trim();
                        if (string.IsNullOrWhiteSpace(text)) continue;
                        _context.CaseStructures.Add(new CaseStructure
                        {
                            CaseStructureId = Guid.NewGuid(),
                            CaseJudgmentId = judgmentId,
                            StructureOrder = structOrder++,
                            StructureType = "PARAGRAPH",
                            Content = text,
                            Active = true,
                            CreatedAt = now,
                            CreatedBy = uid,
                            UpdatedAt = now,
                            UpdatedBy = uid
                        });
                    }
                }
                catch { /* ignore malformed XML when extracting fallback paragraphs */ }
            }

            int tableOrder = 1;
            var tableXmlSource = !string.IsNullOrWhiteSpace(req.PageTablesXml) ? req.PageTablesXml : req.TablesXml;
            if (!string.IsNullOrWhiteSpace(tableXmlSource))
            {
                try
                {
                    var tx = XDocument.Parse(tableXmlSource);
                    foreach (var tbl in tx.Descendants().Where(e => e.Name.LocalName.Equals("table", StringComparison.OrdinalIgnoreCase)))
                    {
                        var rows = tbl.Descendants().Where(e => e.Name.LocalName.Equals("tr", StringComparison.OrdinalIgnoreCase) || e.Name.LocalName.Equals("row", StringComparison.OrdinalIgnoreCase)).ToList();
                        var firstRowCols = rows.FirstOrDefault()?.Elements().Count() ?? 0;
                        int? pageNo = int.TryParse(tbl.Attribute("page")?.Value ?? tbl.Parent?.Attribute("page")?.Value, out var pn) ? pn : null;

                        _context.CaseExtractedTables.Add(new CaseExtractedTable
                        {
                            CaseExtractedTableId = Guid.NewGuid(),
                            CaseJudgmentId = judgmentId,
                            TableOrder = tableOrder++,
                            PageNumber = pageNo,
                            TableTitle = tbl.Attribute("title")?.Value ?? $"Table {tableOrder - 1}",
                            RowCount = rows.Count,
                            ColCount = firstRowCols,
                            TableXml = tbl.ToString(SaveOptions.DisableFormatting),
                            Active = true,
                            CreatedAt = now,
                            CreatedBy = uid,
                            UpdatedAt = now,
                            UpdatedBy = uid
                        });
                    }
                }
                catch { /* ignore malformed table XML */ }
            }

            var safeFileName = string.IsNullOrWhiteSpace(req.OriginalFileName) ? $"{docId}.pdf" : Path.GetFileName(req.OriginalFileName);
            var storageKey = $"{judgmentId:N}_{safeFileName}";
            var fullPath = Path.Combine(_storageRoot, storageKey);
            if (req.PdfBytes.Length > 0)
            {
                await File.WriteAllBytesAsync(fullPath, req.PdfBytes, ct);
            }

            var digest = req.PdfBytes.Length > 0 ? SHA256.HashData(req.PdfBytes) : null;
            var docFileId = Guid.NewGuid();
            _context.CaseDocumentFiles.Add(new CaseDocumentFile
            {
                CaseDocumentFileId = docFileId,
                CaseJudgmentId = judgmentId,
                ExtractionStatusId = status.ExtractionStatusId,
                OriginalFileName = safeFileName,
                StorageKey = storageKey,
                MediaType = "application/pdf",
                ByteCount = req.PdfBytes.LongLength,
                Sha256Digest = digest,
                Active = true,
                CreatedAt = now,
                CreatedBy = uid,
                UpdatedAt = now,
                UpdatedBy = uid
            });

            if (req.IsScanned)
            {
                _context.CaseScannedPdfDocuments.Add(new CaseScannedPdfDocument
                {
                    ScannedPdfDocumentId = Guid.NewGuid(),
                    CaseDocumentFileId = docFileId,
                    ExtractionStatusId = status.ExtractionStatusId,
                    PhysicalPageCount = req.PageCount > 0 ? req.PageCount : null,
                    OcrEngineName = req.OcrEngineName ?? "Tesseract",
                    OcrEngineVersion = req.OcrEngineVersion,
                    HasSearchableText = false,
                    Active = true,
                    CreatedAt = now,
                    CreatedBy = uid,
                    UpdatedAt = now,
                    UpdatedBy = uid
                });
            }

            await _context.SaveChangesAsync(ct);

            return new SaveCaseLawResult(
                judgmentId,
                docFileId,
                pubType,
                nextVersion,
                storageKey,
                docId,
                title,
                partyOrder - 1,
                structOrder - 1,
                tableOrder - 1);
        }

        private static string ResolvePublicationType(string? explicitType, string? docId, string? fileName)
        {
            if (!string.IsNullOrWhiteSpace(explicitType))
            {
                var up = explicitType.Trim().ToUpperInvariant();
                if (up is "CLJU" or "ILRU" or "SMCU" or "ARTICLE" or "OTHER")
                    return up;
            }

            var probe = $"{docId} {fileName}".ToUpperInvariant();
            if (probe.Contains("ILRU")) return "ILRU";
            if (probe.Contains("SMCU")) return "SMCU";
            if (probe.Contains("CLJU")) return "CLJU";
            return "CLJU";
        }
    }

    public sealed class UpdateCaseJudgmentMetadataCommandHandler : IRequestHandler<UpdateCaseJudgmentMetadataCommand, bool>
    {
        private readonly IApplicationDbContext _context;
        public UpdateCaseJudgmentMetadataCommandHandler(IApplicationDbContext context) => _context = context;

        public async Task<bool> Handle(UpdateCaseJudgmentMetadataCommand cmd, CancellationToken ct)
        {
            var entity = await _context.CaseJudgments
                .FirstOrDefaultAsync(j => j.CaseJudgmentId == cmd.Id && j.DeletedAt == null, ct);
            if (entity == null) return false;

            var r = cmd.Request;
            entity.DocumentId = r.DocumentId ?? entity.DocumentId;
            entity.CaseNumber = r.CaseNumber ?? entity.CaseNumber;
            entity.CaseNumberDisplay = r.CaseNumberDisplay ?? entity.CaseNumberDisplay;
            entity.Title = r.Title ?? entity.Title;
            entity.Court = r.Court ?? entity.Court;
            entity.CourtId = r.CourtId ?? entity.CourtId;
            entity.TrialType = r.TrialType ?? entity.TrialType;
            entity.Judge = r.Judge ?? entity.Judge;
            entity.JudgmentDate = r.JudgmentDate ?? entity.JudgmentDate;
            entity.Counsel = r.Counsel ?? entity.Counsel;
            entity.Language = r.Language ?? entity.Language;
            entity.NeedsReview = r.NeedsReview;
            entity.UpdatedAt = DateTime.UtcNow;
            entity.UpdatedBy = r.UpdatedBy == Guid.Empty ? entity.UpdatedBy : r.UpdatedBy;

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
            var entity = await _context.CaseJudgments
                .FirstOrDefaultAsync(j => j.CaseJudgmentId == cmd.Id && j.DeletedAt == null, ct);
            if (entity == null) return false;

            var now = DateTime.UtcNow;
            entity.Active = false;
            entity.DeletedAt = now;
            entity.UpdatedAt = now;
            if (cmd.DeletedBy != Guid.Empty) entity.UpdatedBy = cmd.DeletedBy;

            await _context.SaveChangesAsync(ct);
            return true;
        }
    }
}
