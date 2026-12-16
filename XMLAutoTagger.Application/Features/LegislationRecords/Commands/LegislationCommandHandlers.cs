using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using XMLAutoTagger.Domain.Entities.Legislation;
using XMLAutoTagger.Domain.Interfaces;

namespace XMLAutoTagger.Application.Features.LegislationRecords.Commands
{
    public sealed class CreateActSubjectCommandHandler : IRequestHandler<CreateActSubjectCommand, ActSubjectDto>
    {
        private static readonly Guid SystemUserFallback = Guid.Parse("00000000-0000-0000-0000-000000000001");
        private readonly IApplicationDbContext _context;

        public CreateActSubjectCommandHandler(IApplicationDbContext context) => _context = context;

        public async Task<ActSubjectDto> Handle(CreateActSubjectCommand cmd, CancellationToken ct)
        {
            var req = cmd.Request;
            var code = req.Code.Trim().ToUpperInvariant();
            var name = req.Name.Trim();
            if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(name))
                throw new ArgumentException("Subject code and name are required.");

            var uid = req.UserId == Guid.Empty ? SystemUserFallback : req.UserId;
            var entity = new ActSubject
            {
                ActSubjectsId = Guid.NewGuid(),
                ActSubjectsCode = code,
                ActSubjectsName = name,
                DisplayOrder = req.DisplayOrder,
                Active = true,
                CreatedBy = uid,
                UpdatedBy = uid
            };

            _context.ActSubjects.Add(entity);
            await _context.SaveChangesAsync(ct);

            return new ActSubjectDto(entity.ActSubjectsId, entity.ActSubjectsCode, entity.ActSubjectsName, entity.DisplayOrder);
        }
    }

    public sealed class SavePrincipalActFromXmlCommandHandler : IRequestHandler<SavePrincipalActFromXmlCommand, SavePrincipalActResult>
    {
        private static readonly Guid SystemUserFallback = Guid.Parse("00000000-0000-0000-0000-000000000001");
        private readonly IApplicationDbContext _context;
        private readonly string _storageRoot;

        public SavePrincipalActFromXmlCommandHandler(IApplicationDbContext context, IConfiguration configuration)
        {
            _context = context;
            var outputDir = configuration["OcrSettings:OutputDirectory"] ?? Path.Combine(AppContext.BaseDirectory, "Output");
            _storageRoot = Path.Combine(outputDir, "legislation_pdfs");
            Directory.CreateDirectory(_storageRoot);
        }

        public async Task<SavePrincipalActResult> Handle(SavePrincipalActFromXmlCommand cmd, CancellationToken ct)
        {
            var req = cmd.Request;
            var xdoc = XDocument.Parse(req.XmlContent);
            var root = xdoc.Root ?? throw new InvalidOperationException("XML root element is missing.");
            var legEl = root.Element("LEGISLATION") ?? throw new InvalidOperationException("<LEGISLATION> element is missing.");

            var uid = req.UserId == Guid.Empty ? SystemUserFallback : req.UserId;
            var level = legEl.Attribute("LEVEL")?.Value?.Trim();
            if (string.IsNullOrEmpty(level)) level = req.IsAmending ? "STATEAMENDING" : "FEDERALPRINCIPAL";

            string? Val(string name) => legEl.Element(name)?.Value?.Trim();
            var number = Val("NUMBER") ?? Path.GetFileNameWithoutExtension(req.OriginalFileName);
            var title = Val("TITLE") ?? number;
            var language = Val("LANGUAGE") ?? req.Language;

            var targetTypeCode = req.IsAmending ? "AMENDING_ACT" : "PRINCIPAL_ACT";
            var lookupType = await _context.FileTypes.AsNoTracking()
                .Include(t => t.FileCategory).ThenInclude(c => c.Jurisdiction)
                .FirstOrDefaultAsync(t =>
                    t.DeletedAt == null && t.TypeCode == targetTypeCode &&
                    t.FileCategory.DeletedAt == null && t.FileCategory.CategoryCode == "ACTS" &&
                    t.FileCategory.Jurisdiction.DeletedAt == null && t.FileCategory.Jurisdiction.JurisdictionCode == "FEDERAL", ct);

            var targetStatusCode = req.IsScanned ? "NEEDS_REVIEW" : "EXTRACTED";
            var status = await _context.ExtractionStatuses.AsNoTracking()
                .FirstOrDefaultAsync(s => s.StatusCode == targetStatusCode && s.DeletedAt == null, ct)
                ?? throw new InvalidOperationException($"Missing extraction_status '{targetStatusCode}'.");

            var maxVer = await _context.LegislationRecords.AsNoTracking()
                .Where(l => l.DeletedAt == null &&
                            (l.Number ?? "").ToLower() == number.ToLower() &&
                            (l.Language ?? "").ToLower() == language.ToLower())
                .Select(l => (int?)l.VersionNumber)
                .MaxAsync(ct) ?? 0;

            var nextVersion = maxVer + 1;
            var versionLabel = string.IsNullOrWhiteSpace(req.VersionLabel)
                ? $"v{nextVersion} ({DateTime.UtcNow:yyyy-MM-dd})"
                : req.VersionLabel.Trim();

            var legislationId = Guid.NewGuid();
            var legEntity = new LegislationRecord
            {
                LegislationId = legislationId,
                LegislationLevel = level,
                WebsiteList = Val("WEBSITELIST"),
                LegislationType = Val("TYPE"),
                LegislationSubject = Val("SUBJECT"),
                LegislationCategory = Val("CATEGORY"),
                Country = Val("COUNTRY") ?? "MALAYSIA",
                Language = language,
                RoyalAssent = ParseFlexDate(Val("ROYALASSENT")),
                TableInParliament = ParseFlexDate(Val("TABLEINPARLIAMENT")),
                Number = number,
                Title = title,
                StateApplied = Val("STATEAPPLIED"),
                PrincipalActDfn = Val("PRINCIPALACTDFN"),
                PrincipalActNo = Val("PRINCIPALACTNO"),
                PrincipalActTitle = Val("PRINCIPALACTTITLE"),
                InForceFrom = ParseFlexDate(Val("INFORCEFROM")),
                GazetteDate = ParseFlexDate(Val("GAZETTEDATE")),
                LegislationAmend = req.IsAmending,
                VersionNumber = nextVersion,
                VersionLabel = versionLabel,
                JurisdictionId = lookupType?.FileCategory.JurisdictionId,
                FileCategoryId = lookupType?.FileCategoryId,
                FileTypeId = lookupType?.FileTypeId,
                ActSubjectsId = req.ActSubjectsId,
                Active = true,
                CreatedBy = uid,
                UpdatedBy = uid
            };
            _context.LegislationRecords.Add(legEntity);

            // 1. Preamble
            int preambleCount = 0;
            var preambleEl = legEl.Element("PREAMBLE");
            if (preambleEl != null)
            {
                var pOrder = 1;
                foreach (var p in preambleEl.Elements("p"))
                {
                    var text = ExtractInnerText(p);
                    if (string.IsNullOrWhiteSpace(text)) continue;
                    _context.LegislationPreambles.Add(new LegislationPreamble
                    {
                        LegislationPreambleId = Guid.NewGuid(),
                        LegislationId = legislationId,
                        ParaOrder = pOrder++,
                        Content = text,
                        Active = true,
                        CreatedBy = uid,
                        UpdatedBy = uid
                    });
                    preambleCount++;
                }
            }

            // 2. Parts / Sections / Paragraphs
            int partCount = 0, sectionCount = 0, paraCount = 0;
            int sectionOrderCounter = 1;
            int topPartOrder = 1;

            void AddSection(XElement secEl, Guid? partId)
            {
                var secId = Guid.NewGuid();
                _context.LegislationSections.Add(new LegislationSection
                {
                    LegislationSectionId = secId,
                    LegislationId = legislationId,
                    LegislationPartId = partId,
                    SectionOrder = sectionOrderCounter++,
                    SectionNo = secEl.Descendants("SNO").FirstOrDefault()?.Value?.Trim(),
                    SectionTitle = secEl.Descendants("ST").FirstOrDefault()?.Value?.Trim(),
                    Active = true,
                    CreatedBy = uid,
                    UpdatedBy = uid
                });
                sectionCount++;

                int pOrder = 1;
                foreach (var child in secEl.Elements())
                {
                    var cname = child.Name.LocalName.ToUpperInvariant();
                    if (cname == "P")
                    {
                        bool hasHeaderOnly = child.Descendants("SNO").Any() || child.Descendants("ST").Any();
                        var text = ExtractParagraphBody(child);
                        if (hasHeaderOnly && string.IsNullOrWhiteSpace(text)) continue;
                        if (string.IsNullOrWhiteSpace(text)) continue;

                        _context.LegislationSectionParas.Add(new LegislationSectionPara
                        {
                            SectionParaId = Guid.NewGuid(),
                            SectionId = secId,
                            ParaOrder = pOrder++,
                            Content = text,
                            Active = true,
                            CreatedBy = uid,
                            UpdatedBy = uid
                        });
                        paraCount++;
                    }
                    else if (cname == "BLOCKQUOTE")
                    {
                        foreach (var bqP in child.Elements("p"))
                        {
                            var text = ExtractParagraphBody(bqP);
                            if (string.IsNullOrWhiteSpace(text)) continue;
                            _context.LegislationSectionParas.Add(new LegislationSectionPara
                            {
                                SectionParaId = Guid.NewGuid(),
                                SectionId = secId,
                                ParaOrder = pOrder++,
                                Content = text,
                                Active = true,
                                CreatedBy = uid,
                                UpdatedBy = uid
                            });
                            paraCount++;
                        }
                    }
                }
            }

            void AddPartOrSection(XElement el, Guid? parentPartId, int levelDepth, int siblingOrder)
            {
                var tag = el.Name.LocalName.ToUpperInvariant();
                if (tag is "PART" or "SUBPART" or "DIVISION" or "CHAPTER" or "HEADING")
                {
                    var partId = Guid.NewGuid();
                    _context.LegislationParts.Add(new LegislationPart
                    {
                        LegislationPartId = partId,
                        LegislationId = legislationId,
                        ParentLegislationPartId = parentPartId,
                        PartType = tag,
                        PartLevel = levelDepth,
                        PartOrder = siblingOrder,
                        PartNumber = el.Element("PARTNUMBER")?.Value?.Trim()
                                     ?? el.Element("DIVNUMBER")?.Value?.Trim()
                                     ?? el.Element("CHAPNUMBER")?.Value?.Trim(),
                        PartTitle = el.Element("PARTTITLE")?.Value?.Trim()
                                    ?? el.Element("SUBPARTTITLE")?.Value?.Trim()
                                    ?? el.Element("DIVTITLE")?.Value?.Trim()
                                    ?? el.Element("CHAPTITLE")?.Value?.Trim()
                                    ?? el.Element("HEADINGTITLE")?.Value?.Trim(),
                        Active = true,
                        CreatedBy = uid,
                        UpdatedBy = uid
                    });
                    partCount++;

                    int childPartOrder = 1;
                    foreach (var child in el.Elements())
                    {
                        var cTag = child.Name.LocalName.ToUpperInvariant();
                        if (cTag is "PART" or "SUBPART" or "DIVISION" or "CHAPTER" or "HEADING")
                            AddPartOrSection(child, partId, levelDepth + 1, childPartOrder++);
                        else if (cTag == "SECTION")
                            AddSection(child, partId);
                    }
                }
                else if (tag == "SECTION")
                {
                    AddSection(el, parentPartId);
                }
            }

            foreach (var child in legEl.Elements())
            {
                var tag = child.Name.LocalName.ToUpperInvariant();
                if (tag is "PART" or "SUBPART" or "DIVISION" or "CHAPTER" or "HEADING")
                    AddPartOrSection(child, null, 1, topPartOrder++);
                else if (tag == "SECTION")
                    AddSection(child, null);
            }

            // 3. Save PDF to disk + LegislationDocumentFile
            var safeName = SanitizeFileName(req.OriginalFileName);
            var storageKey = $"{DateTime.UtcNow:yyyyMMdd}/{legislationId:N}_{safeName}";
            var diskPath = Path.Combine(_storageRoot, storageKey.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(diskPath)!);
            if (req.PdfBytes.Length > 0)
                await File.WriteAllBytesAsync(diskPath, req.PdfBytes, ct);

            var docFileId = Guid.NewGuid();
            _context.LegislationDocumentFiles.Add(new LegislationDocumentFile
            {
                LegislationDocumentFileId = docFileId,
                LegislationId = legislationId,
                ExtractionStatusId = status.ExtractionStatusId,
                OriginalFileName = req.OriginalFileName,
                StorageKey = storageKey,
                MediaType = "application/pdf",
                ByteCount = req.PdfBytes.Length,
                Sha256Digest = SHA256.HashData(req.PdfBytes),
                Active = true,
                CreatedBy = uid,
                UpdatedBy = uid
            });

            if (req.IsScanned)
            {
                _context.ScannedPdfDocuments.Add(new ScannedPdfDocument
                {
                    ScannedPdfDocumentId = Guid.NewGuid(),
                    LegislationDocumentFileId = docFileId,
                    ExtractionStatusId = status.ExtractionStatusId,
                    PhysicalPageCount = req.PhysicalPageCount,
                    OcrEngineName = req.OcrEngineName ?? "Tesseract",
                    OcrEngineVersion = req.OcrEngineVersion ?? "5.2.0",
                    HasSearchableText = false,
                    Active = true,
                    CreatedBy = uid,
                    UpdatedBy = uid
                });
            }

            await _context.SaveChangesAsync(ct);

            return new SavePrincipalActResult(
                legislationId, docFileId, nextVersion, storageKey,
                number, title, preambleCount, partCount, sectionCount, paraCount);
        }

        private static string ExtractInnerText(XElement el) =>
            string.Join(" ", el.Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        private static string ExtractParagraphBody(XElement p)
        {
            var clone = new XElement(p);
            foreach (var n in clone.Descendants("SNO").ToList()) n.Remove();
            foreach (var n in clone.Descendants("ST").ToList()) n.Remove();
            return string.Join(" ", clone.Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        }

        private static string SanitizeFileName(string name)
        {
            var safe = Path.GetFileName(string.IsNullOrWhiteSpace(name) ? "document.pdf" : name);
            foreach (var c in Path.GetInvalidFileNameChars()) safe = safe.Replace(c, '_');
            return safe;
        }

        private static DateTime? ParseFlexDate(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return null;
            var cleaned = raw.Trim()
                .Replace("Januari", "January", StringComparison.OrdinalIgnoreCase)
                .Replace("Februari", "February", StringComparison.OrdinalIgnoreCase)
                .Replace("Mac", "March", StringComparison.OrdinalIgnoreCase)
                .Replace("Mei", "May", StringComparison.OrdinalIgnoreCase)
                .Replace("Jun", "June", StringComparison.OrdinalIgnoreCase)
                .Replace("Julai", "July", StringComparison.OrdinalIgnoreCase)
                .Replace("Ogos", "August", StringComparison.OrdinalIgnoreCase)
                .Replace("Oktober", "October", StringComparison.OrdinalIgnoreCase)
                .Replace("Disember", "December", StringComparison.OrdinalIgnoreCase);
            return DateTime.TryParse(cleaned, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out var dt)
                ? dt.Date : null;
        }
    }

    public sealed class UpdateLegislationMetadataCommandHandler : IRequestHandler<UpdateLegislationMetadataCommand, bool>
    {
        private static readonly Guid SystemUserFallback = Guid.Parse("00000000-0000-0000-0000-000000000001");
        private readonly IApplicationDbContext _context;

        public UpdateLegislationMetadataCommandHandler(IApplicationDbContext context) => _context = context;

        public async Task<bool> Handle(UpdateLegislationMetadataCommand cmd, CancellationToken ct)
        {
            var entity = await _context.LegislationRecords
                .FirstOrDefaultAsync(l => l.LegislationId == cmd.LegislationId && l.DeletedAt == null, ct);
            if (entity == null) return false;

            var req = cmd.Request;
            var uid = req.UpdatedBy == Guid.Empty ? SystemUserFallback : req.UpdatedBy;

            entity.WebsiteList = req.WebsiteList;
            entity.LegislationType = req.LegislationType;
            entity.LegislationSubject = req.LegislationSubject;
            entity.LegislationCategory = req.LegislationCategory;
            entity.Country = req.Country;
            entity.Language = req.Language;
            entity.RoyalAssent = req.RoyalAssent?.Date;
            entity.TableInParliament = req.TableInParliament?.Date;
            entity.Number = req.Number;
            entity.Title = req.Title;
            entity.InForceFrom = req.InForceFrom?.Date;
            entity.GazetteDate = req.GazetteDate?.Date;
            entity.VersionLabel = req.VersionLabel;
            entity.StateApplied = req.StateApplied;
            entity.PrincipalActDfn = req.PrincipalActDfn;
            entity.PrincipalActNo = req.PrincipalActNo;
            entity.PrincipalActTitle = req.PrincipalActTitle;
            entity.ActSubjectsId = req.ActSubjectsId;
            entity.UpdatedBy = uid;

            if (!string.IsNullOrWhiteSpace(req.ExtractionStatusCode))
            {
                var status = await _context.ExtractionStatuses.AsNoTracking()
                    .FirstOrDefaultAsync(s => s.StatusCode == req.ExtractionStatusCode.Trim() && s.DeletedAt == null, ct);
                if (status != null)
                {
                    var files = await _context.LegislationDocumentFiles
                        .Where(f => f.LegislationId == cmd.LegislationId && f.DeletedAt == null)
                        .ToListAsync(ct);
                    foreach (var f in files)
                    {
                        f.ExtractionStatusId = status.ExtractionStatusId;
                        f.UpdatedBy = uid;
                    }
                }
            }

            await _context.SaveChangesAsync(ct);
            return true;
        }
    }

    public sealed class UpdateLegislationSectionCommandHandler : IRequestHandler<UpdateLegislationSectionCommand, bool>
    {
        private static readonly Guid SystemUserFallback = Guid.Parse("00000000-0000-0000-0000-000000000001");
        private readonly IApplicationDbContext _context;

        public UpdateLegislationSectionCommandHandler(IApplicationDbContext context) => _context = context;

        public async Task<bool> Handle(UpdateLegislationSectionCommand cmd, CancellationToken ct)
        {
            var sec = await _context.LegislationSections
                .Include(s => s.Paragraphs)
                .FirstOrDefaultAsync(s => s.LegislationSectionId == cmd.SectionId && s.LegislationId == cmd.LegislationId && s.DeletedAt == null, ct);
            if (sec == null) return false;

            var req = cmd.Request;
            var uid = req.UpdatedBy == Guid.Empty ? SystemUserFallback : req.UpdatedBy;

            sec.SectionNo = req.SectionNo;
            sec.SectionTitle = req.SectionTitle;
            sec.UpdatedBy = uid;

            var now = DateTime.UtcNow;
            foreach (var oldP in sec.Paragraphs.Where(p => p.DeletedAt == null))
            {
                oldP.DeletedAt = now;
                oldP.Active = false;
                oldP.UpdatedBy = uid;
            }

            int order = 1;
            foreach (var text in req.Paragraphs.Where(x => !string.IsNullOrWhiteSpace(x)))
            {
                _context.LegislationSectionParas.Add(new LegislationSectionPara
                {
                    SectionParaId = Guid.NewGuid(),
                    SectionId = sec.LegislationSectionId,
                    ParaOrder = order++,
                    Content = text.Trim(),
                    Active = true,
                    CreatedBy = uid,
                    UpdatedBy = uid
                });
            }

            await _context.SaveChangesAsync(ct);
            return true;
        }
    }

    public sealed class UpsertLegislationPreambleCommandHandler : IRequestHandler<UpsertLegislationPreambleCommand, Guid>
    {
        private static readonly Guid SystemUserFallback = Guid.Parse("00000000-0000-0000-0000-000000000001");
        private readonly IApplicationDbContext _context;

        public UpsertLegislationPreambleCommandHandler(IApplicationDbContext context) => _context = context;

        public async Task<Guid> Handle(UpsertLegislationPreambleCommand cmd, CancellationToken ct)
        {
            var req = cmd.Request;
            var uid = req.UpdatedBy == Guid.Empty ? SystemUserFallback : req.UpdatedBy;

            if (req.LegislationPreambleId.HasValue && req.LegislationPreambleId.Value != Guid.Empty)
            {
                var existing = await _context.LegislationPreambles
                    .FirstOrDefaultAsync(p => p.LegislationPreambleId == req.LegislationPreambleId.Value && p.LegislationId == cmd.LegislationId && p.DeletedAt == null, ct);
                if (existing != null)
                {
                    existing.Content = req.Content;
                    existing.UpdatedBy = uid;
                    await _context.SaveChangesAsync(ct);
                    return existing.LegislationPreambleId;
                }
            }

            var maxOrd = await _context.LegislationPreambles.AsNoTracking()
                .Where(p => p.LegislationId == cmd.LegislationId && p.DeletedAt == null)
                .Select(p => (int?)p.ParaOrder)
                .MaxAsync(ct) ?? 0;

            var created = new LegislationPreamble
            {
                LegislationPreambleId = Guid.NewGuid(),
                LegislationId = cmd.LegislationId,
                ParaOrder = maxOrd + 1,
                Content = req.Content,
                Active = true,
                CreatedBy = uid,
                UpdatedBy = uid
            };
            _context.LegislationPreambles.Add(created);
            await _context.SaveChangesAsync(ct);
            return created.LegislationPreambleId;
        }
    }

    public sealed class DeleteLegislationRecordCommandHandler : IRequestHandler<DeleteLegislationRecordCommand, bool>
    {
        private static readonly Guid SystemUserFallback = Guid.Parse("00000000-0000-0000-0000-000000000001");
        private readonly IApplicationDbContext _context;

        public DeleteLegislationRecordCommandHandler(IApplicationDbContext context) => _context = context;

        public async Task<bool> Handle(DeleteLegislationRecordCommand cmd, CancellationToken ct)
        {
            var entity = await _context.LegislationRecords
                .FirstOrDefaultAsync(l => l.LegislationId == cmd.LegislationId && l.DeletedAt == null, ct);
            if (entity == null) return false;

            var uid = cmd.DeletedBy == Guid.Empty ? SystemUserFallback : cmd.DeletedBy;
            entity.DeletedAt = DateTime.UtcNow;
            entity.Active = false;
            entity.UpdatedBy = uid;

            await _context.SaveChangesAsync(ct);
            return true;
        }
    }
}
