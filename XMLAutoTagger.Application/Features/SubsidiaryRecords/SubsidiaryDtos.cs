using System;
using System.Collections.Generic;

namespace XMLAutoTagger.Application.Features.SubsidiaryRecords
{
    public sealed class SaveSubsidiaryFromXmlRequest
    {
        public string XmlContent { get; set; } = string.Empty;
        public string PuKind { get; set; } = "PUA"; // "PUA" | "PUB"
        public string OriginalFileName { get; set; } = string.Empty;
        public byte[] PdfBytes { get; set; } = Array.Empty<byte>();
        public string Language { get; set; } = "ENGLISH";
        public string? VersionLabel { get; set; }
        public Guid? ActSubjectsId { get; set; }
        public Guid UserId { get; set; }
        public bool IsScanned { get; set; }
        public string? OcrEngineName { get; set; }
        public string? OcrEngineVersion { get; set; }
        public int? PhysicalPageCount { get; set; }
    }

    public sealed record SaveSubsidiaryResult(
        Guid SubsidiaryLegislationId,
        Guid DocumentFileId,
        string PuKind,
        int VersionNumber,
        string StorageKey,
        string Number,
        string Title,
        int PreambleCount,
        int SectionCount,
        int ParagraphCount,
        int ScheduleCount,
        int TableCount);

    public sealed record SubsidiarySummaryDto(
        Guid SubsidiaryLegislationId,
        string PuKind,
        string LegislationLevel,
        string? Number,
        string? Title,
        string? Language,
        string? LegislationType,
        string? PrincipalActNo,
        int VersionNumber,
        string? VersionLabel,
        DateTime? GazetteDate,
        DateTime? InForceFrom,
        string? SubjectName,
        string? StatusCode,
        string? StatusName,
        string? OriginalFileName,
        int SectionCount,
        int ScheduleCount,
        Guid CreatedBy,
        string? CreatedByName,
        DateTime CreatedAt,
        DateTime UpdatedAt);

    public sealed class SubsidiaryFilter
    {
        public string? Query { get; set; }
        public string? PuKind { get; set; }
        public string? Language { get; set; }
        public string? StatusCode { get; set; }
        public Guid? SubjectId { get; set; }
        public Guid? CreatedBy { get; set; }
        public int Limit { get; set; } = 100;
    }

    public sealed record SubsidiaryPreambleDto(Guid SubsidiaryPreambleId, int ParaOrder, string Content);
    public sealed record SubsidiaryParaDto(Guid SubsidiarySectionParaId, int ParaOrder, string Content);
    public sealed record SubsidiarySectionDto(Guid SubsidiarySectionId, int SectionOrder, string? SectionNo, string? SectionTitle, List<SubsidiaryParaDto> Paragraphs);
    public sealed record SubsidiaryTableDto(Guid SubsidiaryScheduleTableId, int TableOrder, string? TableTitle, int RowCount, int ColCount, string? TableHtml);
    public sealed record SubsidiaryScheduleDto(Guid SubsidiaryScheduleId, int ScheduleOrder, string ScheduleType, string? ScheduleLabel, string? ScheduleTitle, string? ContentText, string? ContentHtml, List<SubsidiaryTableDto> Tables);
    public sealed record SubsidiaryFileDto(Guid SubsidiaryDocumentFileId, string ExtractionStatusCode, string ExtractionStatusName, string OriginalFileName, string StorageKey, long? ByteCount, string? Sha256Hex, DateTime CreatedAt);

    public sealed record SubsidiaryDetailDto(
        Guid SubsidiaryLegislationId,
        string PuKind,
        string LegislationLevel,
        string? WebsiteList,
        string? LegislationType,
        string? LegislationSubject,
        string? LegislationCategory,
        string? Country,
        string? Language,
        string? Number,
        string? Title,
        string? PrincipalActNo,
        string? PrincipalActTitle,
        Guid? PrincipalLegislationId,
        DateTime? InForceFrom,
        DateTime? GazetteDate,
        DateTime? MadeDate,
        string? Signatory,
        int VersionNumber,
        string? VersionLabel,
        Guid? ActSubjectsId,
        Guid CreatedBy,
        string? CreatedByName,
        DateTime CreatedAt,
        DateTime UpdatedAt,
        List<SubsidiaryPreambleDto> Preamble,
        List<SubsidiarySectionDto> Sections,
        List<SubsidiaryScheduleDto> Schedules,
        SubsidiaryFileDto? DocumentFile);

    public sealed class UpdateSubsidiaryMetadataRequest
    {
        public string? WebsiteList { get; set; }
        public string? LegislationType { get; set; }
        public string? LegislationSubject { get; set; }
        public string? LegislationCategory { get; set; }
        public string? Country { get; set; }
        public string? Language { get; set; }
        public string? Number { get; set; }
        public string? Title { get; set; }
        public string? PrincipalActNo { get; set; }
        public string? PrincipalActTitle { get; set; }
        public DateTime? InForceFrom { get; set; }
        public DateTime? GazetteDate { get; set; }
        public DateTime? MadeDate { get; set; }
        public string? Signatory { get; set; }
        public string? VersionLabel { get; set; }
        public Guid? ActSubjectsId { get; set; }
        public string? ExtractionStatusCode { get; set; }
        public Guid UpdatedBy { get; set; }
    }

    public sealed class UpdateSubsidiarySectionRequest
    {
        public string? SectionNo { get; set; }
        public string? SectionTitle { get; set; }
        public List<string> Paragraphs { get; set; } = new();
        public Guid UpdatedBy { get; set; }
    }
}
