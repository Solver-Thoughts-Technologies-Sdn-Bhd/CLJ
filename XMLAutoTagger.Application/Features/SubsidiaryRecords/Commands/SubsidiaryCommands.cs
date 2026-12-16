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
using XMLAutoTagger.Domain.Entities.Subsidiary;
using XMLAutoTagger.Domain.Interfaces;

namespace XMLAutoTagger.Application.Features.SubsidiaryRecords.Commands
{
    public sealed record SaveSubsidiaryFromXmlCommand(SaveSubsidiaryFromXmlRequest Request) : IRequest<SaveSubsidiaryResult>;
    public sealed record UpdateSubsidiaryMetadataCommand(Guid Id, UpdateSubsidiaryMetadataRequest Request) : IRequest<bool>;
    public sealed record UpdateSubsidiarySectionCommand(Guid Id, Guid SectionId, UpdateSubsidiarySectionRequest Request) : IRequest<bool>;
    public sealed record DeleteSubsidiaryRecordCommand(Guid Id, Guid DeletedBy) : IRequest<bool>;

    public sealed class SaveSubsidiaryFromXmlCommandHandler : IRequestHandler<SaveSubsidiaryFromXmlCommand, SaveSubsidiaryResult>
    {
        private static readonly Guid SystemUserFallback = Guid.Parse("00000000-0000-0000-0000-000000000001");
        private readonly IApplicationDbContext _context;
        private readonly string _storageRoot;

        public SaveSubsidiaryFromXmlCommandHandler(IApplicationDbContext context, IConfiguration configuration)
        {
            _context = context;
            var outputDir = configuration["OcrSettings:OutputDirectory"] ?? Path.Combine(AppContext.BaseDirectory, "Output");
            _storageRoot = Path.Combine(outputDir, "subsidiary_pdfs");
            Directory.CreateDirectory(_storageRoot);
        }

        public async Task<SaveSubsidiaryResult> Handle(SaveSubsidiaryFromXmlCommand cmd, CancellationToken ct)
        {
            var req = cmd.Request;
            var xdoc = XDocument.Parse(req.XmlContent);
            var root = xdoc.Root ?? throw new InvalidOperationException("XML root element is missing.");
            var legEl = root.Element("LEGISLATION") ?? throw new InvalidOperationException("<LEGISLATION> element is missing.");

            var uid = req.UserId == Guid.Empty ? SystemUserFallback : req.UserId;
            var puKind = req.PuKind.Trim().ToUpperInvariant() == "PUB" ? "PUB" : "PUA";
            var level = legEl.Attribute("LEVEL")?.Value?.Trim() ?? (puKind == "PUB" ? "FEDERALPUB" : "FEDERALPUA");

            string? Val(string name) => legEl.Element(name)?.Value?.Trim();
            var number = Val("NUMBER") ?? Path.GetFileNameWithoutExtension(req.OriginalFileName);
            var title = Val("TITLE") ?? number;
            var language = Val("LANGUAGE") ?? req.Language;
            var principalActNo = Val("PRINCIPALACTNO");

            var lookupType = await _context.FileTypes.AsNoTracking()
                .Include(t => t.FileCategory).ThenInclude(c => c.Jurisdiction)
                .FirstOrDefaultAsync(t =>
                    t.DeletedAt == null && t.TypeCode == puKind &&
                    t.FileCategory.DeletedAt == null && t.FileCategory.CategoryCode == "GAZETTES" &&
                    t.FileCategory.Jurisdiction.DeletedAt == null && t.FileCategory.Jurisdiction.JurisdictionCode == "FEDERAL", ct);

            var targetStatusCode = req.IsScanned ? "NEEDS_REVIEW" : "EXTRACTED";
            var status = await _context.ExtractionStatuses.AsNoTracking()
                .FirstOrDefaultAsync(s => s.StatusCode == targetStatusCode && s.DeletedAt == null, ct)
                ?? throw new InvalidOperationException($"Missing extraction_status '{targetStatusCode}'.");

            Guid? principalLegId = null;
            if (!string.IsNullOrWhiteSpace(principalActNo))
            {
                var pno = principalActNo.Trim().ToLowerInvariant();
                principalLegId = await _context.LegislationRecords.AsNoTracking()
                    .Where(l => l.DeletedAt == null && l.Active && l.Number != null && l.Number.ToLower() == pno)
                    .Select(l => (Guid?)l.LegislationId)
                    .FirstOrDefaultAsync(ct);
            }

            var maxVer = await _context.SubsidiaryLegislations.AsNoTracking()
                .Where(l => l.DeletedAt == null &&
                            l.PuKind == puKind &&
                            (l.Number ?? "").ToLower() == number.ToLower() &&
                            (l.Language ?? "").ToLower() == language.ToLower())
                .Select(l => (int?)l.VersionNumber)
                .MaxAsync(ct) ?? 0;

            var nextVersion = maxVer + 1;
            var versionLabel = string.IsNullOrWhiteSpace(req.VersionLabel)
                ? $"v{nextVersion} ({DateTime.UtcNow:yyyy-MM-dd})"
                : req.VersionLabel.Trim();

            var subId = Guid.NewGuid();
            _context.SubsidiaryLegislations.Add(new SubsidiaryLegislation
            {
                SubsidiaryLegislationId = subId,
                PuKind = puKind,
                LegislationLevel = level,
                WebsiteList = Val("WEBSITELIST"),
                LegislationType = Val("TYPE"),
                LegislationSubject = Val("SUBJECT"),
                LegislationCategory = Val("CATEGORY"),
                Country = Val("COUNTRY") ?? "MALAYSIA",
                Language = language,
                Number = number,
                Title = title,
                PrincipalActNo = principalActNo,
                PrincipalActTitle = Val("PRINCIPALACTTITLE"),
                PrincipalLegislationId = principalLegId,
                InForceFrom = ParseFlexDate(Val("INFORCEFROM")),
                GazetteDate = ParseFlexDate(Val("GAZETTEDATE")),
                VersionNumber = nextVersion,
                VersionLabel = versionLabel,
                JurisdictionId = lookupType?.FileCategory.JurisdictionId,
                FileCategoryId = lookupType?.FileCategoryId,
                FileTypeId = lookupType?.FileTypeId,
                ActSubjectsId = req.ActSubjectsId,
                Active = true,
                CreatedBy = uid,
                UpdatedBy = uid
            });

            // 1. Preamble
            int preambleCount = 0;
            var preambleEl = legEl.Element("PREAMBLE");
            if (preambleEl != null)
            {
                int pOrder = 1;
                foreach (var p in preambleEl.Elements("p"))
                {
                    var text = CleanText(p.Value);
                    if (string.IsNullOrWhiteSpace(text)) continue;
                    _context.SubsidiaryPreambles.Add(new SubsidiaryPreamble
                    {
                        SubsidiaryPreambleId = Guid.NewGuid(),
                        SubsidiaryLegislationId = subId,
                        ParaOrder = pOrder++,
                        Content = text,
                        Active = true,
                        CreatedBy = uid,
                        UpdatedBy = uid
                    });
                    preambleCount++;
                }
            }

            // 2. Sections & Paragraphs
            int sectionCount = 0, paraCount = 0, secOrder = 1;
            foreach (var secEl in legEl.Descendants("SECTION"))
            {
                var secId = Guid.NewGuid();
                _context.SubsidiarySections.Add(new SubsidiarySection
                {
                    SubsidiarySectionId = secId,
                    SubsidiaryLegislationId = subId,
                    SectionOrder = secOrder++,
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
                        _context.SubsidiarySectionParas.Add(new SubsidiarySectionPara
                        {
                            SubsidiarySectionParaId = Guid.NewGuid(),
                            SubsidiarySectionId = secId,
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
                            _context.SubsidiarySectionParas.Add(new SubsidiarySectionPara
                            {
                                SubsidiarySectionParaId = Guid.NewGuid(),
                                SubsidiarySectionId = secId,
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

            // 3. Schedules / Forms / Tables
            int scheduleCount = 0, tableCount = 0, schOrder = 1;
            foreach (var el in legEl.Elements().Where(e =>
                e.Name.LocalName.Equals("SCHEDULE", StringComparison.OrdinalIgnoreCase) ||
                e.Name.LocalName.Equals("APPENDIX", StringComparison.OrdinalIgnoreCase) ||
                e.Name.LocalName.Equals("FORM", StringComparison.OrdinalIgnoreCase)))
            {
                var schId = Guid.NewGuid();
                var tables = el.Descendants().Where(t => t.Name.LocalName.Equals("table", StringComparison.OrdinalIgnoreCase)).ToList();
                _context.SubsidiarySchedules.Add(new SubsidiarySchedule
                {
                    SubsidiaryScheduleId = schId,
                    SubsidiaryLegislationId = subId,
                    ScheduleOrder = schOrder++,
                    ScheduleType = el.Name.LocalName.ToUpperInvariant(),
                    ScheduleLabel = el.Element("LABEL")?.Value?.Trim() ?? el.Attribute("LABEL")?.Value?.Trim(),
                    ScheduleTitle = el.Element("TITLE")?.Value?.Trim(),
                    ContentText = CleanText(el.Value),
                    ContentHtml = el.ToString(SaveOptions.None),
                    Active = true,
                    CreatedBy = uid,
                    UpdatedBy = uid
                });
                scheduleCount++;

                int tOrder = 1;
                foreach (var tbl in tables)
                {
                    var rows = tbl.Descendants().Where(r => r.Name.LocalName.Equals("tr", StringComparison.OrdinalIgnoreCase)).ToList();
                    var cols = rows.FirstOrDefault()?.Descendants().Count(c =>
                        c.Name.LocalName.Equals("td", StringComparison.OrdinalIgnoreCase) ||
                        c.Name.LocalName.Equals("th", StringComparison.OrdinalIgnoreCase)) ?? 0;

                    _context.SubsidiaryScheduleTables.Add(new SubsidiaryScheduleTable
                    {
                        SubsidiaryScheduleTableId = Guid.NewGuid(),
                        SubsidiaryScheduleId = schId,
                        TableOrder = tOrder++,
                        RowCount = rows.Count,
                        ColCount = cols,
                        TableHtml = tbl.ToString(SaveOptions.None),
                        Active = true,
                        CreatedBy = uid,
                        UpdatedBy = uid
                    });
                    tableCount++;
                }
            }

            // 4. Save PDF + SubsidiaryDocumentFile (linked to UserId)
            var safeName = SanitizeFileName(req.OriginalFileName);
            var storageKey = $"{DateTime.UtcNow:yyyyMMdd}/{subId:N}_{safeName}";
            var diskPath = Path.Combine(_storageRoot, storageKey.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(diskPath)!);
            if (req.PdfBytes.Length > 0)
                await File.WriteAllBytesAsync(diskPath, req.PdfBytes, ct);

            var docFileId = Guid.NewGuid();
            _context.SubsidiaryDocumentFiles.Add(new SubsidiaryDocumentFile
            {
                SubsidiaryDocumentFileId = docFileId,
                SubsidiaryLegislationId = subId,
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
                _context.SubsidiaryScannedPdfDocuments.Add(new SubsidiaryScannedPdfDocument
                {
                    ScannedPdfDocumentId = Guid.NewGuid(),
                    SubsidiaryDocumentFileId = docFileId,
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

            return new SaveSubsidiaryResult(
                subId, docFileId, puKind, nextVersion, storageKey,
                number, title, preambleCount, sectionCount, paraCount, scheduleCount, tableCount);
        }

        private static string CleanText(string s) =>
            string.Join(" ", s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        private static string ExtractParagraphBody(XElement p)
        {
            var clone = new XElement(p);
            foreach (var n in clone.Descendants("SNO").ToList()) n.Remove();
            foreach (var n in clone.Descendants("ST").ToList()) n.Remove();
            return CleanText(clone.Value);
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

    public sealed class UpdateSubsidiaryMetadataCommandHandler : IRequestHandler<UpdateSubsidiaryMetadataCommand, bool>
    {
        private static readonly Guid SystemUserFallback = Guid.Parse("00000000-0000-0000-0000-000000000001");
        private readonly IApplicationDbContext _context;
        public UpdateSubsidiaryMetadataCommandHandler(IApplicationDbContext context) => _context = context;

        public async Task<bool> Handle(UpdateSubsidiaryMetadataCommand cmd, CancellationToken ct)
        {
            var e = await _context.SubsidiaryLegislations.FirstOrDefaultAsync(x => x.SubsidiaryLegislationId == cmd.Id && x.DeletedAt == null, ct);
            if (e == null) return false;
            var r = cmd.Request;
            var uid = r.UpdatedBy == Guid.Empty ? SystemUserFallback : r.UpdatedBy;

            e.WebsiteList = r.WebsiteList;
            e.LegislationType = r.LegislationType;
            e.LegislationSubject = r.LegislationSubject;
            e.LegislationCategory = r.LegislationCategory;
            e.Country = r.Country;
            e.Language = r.Language;
            e.Number = r.Number;
            e.Title = r.Title;
            e.PrincipalActNo = r.PrincipalActNo;
            e.PrincipalActTitle = r.PrincipalActTitle;
            e.InForceFrom = r.InForceFrom?.Date;
            e.GazetteDate = r.GazetteDate?.Date;
            e.MadeDate = r.MadeDate?.Date;
            e.Signatory = r.Signatory;
            e.VersionLabel = r.VersionLabel;
            e.ActSubjectsId = r.ActSubjectsId;
            e.UpdatedBy = uid;

            if (!string.IsNullOrWhiteSpace(r.ExtractionStatusCode))
            {
                var status = await _context.ExtractionStatuses.AsNoTracking()
                    .FirstOrDefaultAsync(s => s.StatusCode == r.ExtractionStatusCode.Trim() && s.DeletedAt == null, ct);
                if (status != null)
                {
                    var files = await _context.SubsidiaryDocumentFiles.Where(f => f.SubsidiaryLegislationId == cmd.Id && f.DeletedAt == null).ToListAsync(ct);
                    foreach (var f in files) { f.ExtractionStatusId = status.ExtractionStatusId; f.UpdatedBy = uid; }
                }
            }

            await _context.SaveChangesAsync(ct);
            return true;
        }
    }

    public sealed class UpdateSubsidiarySectionCommandHandler : IRequestHandler<UpdateSubsidiarySectionCommand, bool>
    {
        private static readonly Guid SystemUserFallback = Guid.Parse("00000000-0000-0000-0000-000000000001");
        private readonly IApplicationDbContext _context;
        public UpdateSubsidiarySectionCommandHandler(IApplicationDbContext context) => _context = context;

        public async Task<bool> Handle(UpdateSubsidiarySectionCommand cmd, CancellationToken ct)
        {
            var sec = await _context.SubsidiarySections.Include(s => s.Paragraphs)
                .FirstOrDefaultAsync(s => s.SubsidiarySectionId == cmd.SectionId && s.SubsidiaryLegislationId == cmd.Id && s.DeletedAt == null, ct);
            if (sec == null) return false;

            var uid = cmd.Request.UpdatedBy == Guid.Empty ? SystemUserFallback : cmd.Request.UpdatedBy;
            sec.SectionNo = cmd.Request.SectionNo;
            sec.SectionTitle = cmd.Request.SectionTitle;
            sec.UpdatedBy = uid;

            var now = DateTime.UtcNow;
            foreach (var oldP in sec.Paragraphs.Where(p => p.DeletedAt == null))
            {
                oldP.DeletedAt = now; oldP.Active = false; oldP.UpdatedBy = uid;
            }

            int order = 1;
            foreach (var text in cmd.Request.Paragraphs.Where(x => !string.IsNullOrWhiteSpace(x)))
            {
                _context.SubsidiarySectionParas.Add(new SubsidiarySectionPara
                {
                    SubsidiarySectionParaId = Guid.NewGuid(),
                    SubsidiarySectionId = sec.SubsidiarySectionId,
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

    public sealed class DeleteSubsidiaryRecordCommandHandler : IRequestHandler<DeleteSubsidiaryRecordCommand, bool>
    {
        private static readonly Guid SystemUserFallback = Guid.Parse("00000000-0000-0000-0000-000000000001");
        private readonly IApplicationDbContext _context;
        public DeleteSubsidiaryRecordCommandHandler(IApplicationDbContext context) => _context = context;

        public async Task<bool> Handle(DeleteSubsidiaryRecordCommand cmd, CancellationToken ct)
        {
            var e = await _context.SubsidiaryLegislations.FirstOrDefaultAsync(x => x.SubsidiaryLegislationId == cmd.Id && x.DeletedAt == null, ct);
            if (e == null) return false;
            e.DeletedAt = DateTime.UtcNow;
            e.Active = false;
            e.UpdatedBy = cmd.DeletedBy == Guid.Empty ? SystemUserFallback : cmd.DeletedBy;
            await _context.SaveChangesAsync(ct);
            return true;
        }
    }
}
