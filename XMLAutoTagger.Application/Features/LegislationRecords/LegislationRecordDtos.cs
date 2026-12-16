using System;
using System.Collections.Generic;
using XMLAutoTagger.Application.Features.CaseLawRecords;
using XMLAutoTagger.Application.Features.SubsidiaryRecords;

namespace XMLAutoTagger.Application.Features.LegislationRecords
{
    public sealed record JurisdictionDto(Guid JurisdictionId, string JurisdictionCode, string JurisdictionName, int DisplayOrder);
    public sealed record FileCategoryDto(Guid FileCategoryId, Guid JurisdictionId, string CategoryCode, int CategoryNumber, string CategoryName, bool UsesImplicitType);
    public sealed record FileTypeDto(Guid FileTypeId, Guid FileCategoryId, string TypeCode, string? TypeSuffix, string TypeName, bool IsImplicit);
    public sealed record ExtractionStatusDto(Guid ExtractionStatusId, string StatusCode, string DisplayName, int DisplayOrder);
    public sealed record ActSubjectDto(Guid ActSubjectsId, string ActSubjectsCode, string ActSubjectsName, int DisplayOrder);

    public sealed record LegislationLookupsDto(
        List<JurisdictionDto> Jurisdictions,
        List<FileCategoryDto> FileCategories,
        List<FileTypeDto> FileTypes,
        List<ExtractionStatusDto> ExtractionStatuses,
        List<ActSubjectDto> ActSubjects);

    public sealed class SavePrincipalActFromXmlRequest
    {
        public string XmlContent { get; set; } = string.Empty;
        public string OriginalFileName { get; set; } = string.Empty;
        public byte[] PdfBytes { get; set; } = Array.Empty<byte>();
        public string Language { get; set; } = "ENGLISH";
        public string? VersionLabel { get; set; }
        public string? StateApplied { get; set; }
        public string? PrincipalActDfn { get; set; }
        public string? PrincipalActNo { get; set; }
        public string? PrincipalActTitle { get; set; }
        public Guid? ActSubjectsId { get; set; }
        public Guid UserId { get; set; }
        public bool IsScanned { get; set; }
        public string? OcrEngineName { get; set; }
        public string? OcrEngineVersion { get; set; }
        public int? PhysicalPageCount { get; set; }
        public bool IsAmending { get; set; }
    }

    public sealed record SavePrincipalActResult(
        Guid LegislationId,
        Guid DocumentFileId,
        int VersionNumber,
        string StorageKey,
        string Number,
        string Title,
        int PreambleCount,
        int PartCount,
        int SectionCount,
        int ParagraphCount);

    public sealed record LegislationRecordSummaryDto(
        Guid LegislationId,
        string LegislationLevel,
        bool LegislationAmend,
        string? Number,
        string? Title,
        string? Language,
        int VersionNumber,
        string? VersionLabel,
        DateTime? RoyalAssent,
        DateTime? InForceFrom,
        DateTime? GazetteDate,
        string? SubjectName,
        string? StatusCode,
        string? StatusName,
        string? OriginalFileName,
        long? ByteCount,
        int SectionCount,
        Guid CreatedBy,
        string? CreatedByName,
        DateTime CreatedAt,
        DateTime UpdatedAt);

    public sealed class LegislationRecordFilter
    {
        public string? Query { get; set; }
        public string? Language { get; set; }
        public string? StatusCode { get; set; }
        public Guid? SubjectId { get; set; }
        public Guid? CreatedBy { get; set; }
        public bool? IsAmending { get; set; }
        public int Limit { get; set; } = 100;
    }

    public sealed record PreambleParaDto(Guid LegislationPreambleId, int ParaOrder, string Content);

    public sealed record LegislationPartDto(
        Guid LegislationPartId,
        Guid? ParentLegislationPartId,
        string PartType,
        int PartLevel,
        int PartOrder,
        string? PartNumber,
        string? PartTitle);

    public sealed record SectionParaDto(Guid SectionParaId, int ParaOrder, string Content);

    public sealed record LegislationSectionDto(
        Guid LegislationSectionId,
        Guid? LegislationPartId,
        int SectionOrder,
        string? SectionNo,
        string? SectionTitle,
        List<SectionParaDto> Paragraphs);

    public sealed record DocumentFileDto(
        Guid LegislationDocumentFileId,
        string ExtractionStatusCode,
        string ExtractionStatusName,
        string OriginalFileName,
        string StorageKey,
        string MediaType,
        long? ByteCount,
        string? Sha256Hex,
        DateTime CreatedAt);

    public sealed record ScannedPdfPageDto(
        Guid ScannedPdfPageId,
        int PhysicalPageNumber,
        string? ImageStorageKey,
        string? OcrText,
        decimal? OcrConfidence,
        bool RequiresManualReview);

    public sealed record ScannedPdfDocumentDto(
        Guid ScannedPdfDocumentId,
        string ExtractionStatusCode,
        int? PhysicalPageCount,
        string? OcrEngineName,
        string? OcrEngineVersion,
        bool HasSearchableText,
        List<ScannedPdfPageDto> Pages);

    public sealed record LegislationRecordDetailDto(
        Guid LegislationId,
        string LegislationLevel,
        string? WebsiteList,
        string? LegislationType,
        string? LegislationSubject,
        string? LegislationCategory,
        string? Country,
        string? Language,
        DateTime? RoyalAssent,
        DateTime? TableInParliament,
        string? Number,
        string? Title,
        string? StateApplied,
        string? PrincipalActDfn,
        string? PrincipalActNo,
        string? PrincipalActTitle,
        DateTime? InForceFrom,
        DateTime? GazetteDate,
        bool LegislationAmend,
        int VersionNumber,
        string? VersionLabel,
        Guid? JurisdictionId,
        Guid? FileCategoryId,
        Guid? FileTypeId,
        Guid? ActSubjectsId,
        Guid CreatedBy,
        string? CreatedByName,
        DateTime CreatedAt,
        DateTime UpdatedAt,
        List<PreambleParaDto> Preamble,
        List<LegislationPartDto> Parts,
        List<LegislationSectionDto> Sections,
        DocumentFileDto? DocumentFile,
        ScannedPdfDocumentDto? ScannedDocument);

    public sealed class UpdateLegislationMetadataRequest
    {
        public string? WebsiteList { get; set; }
        public string? LegislationType { get; set; }
        public string? LegislationSubject { get; set; }
        public string? LegislationCategory { get; set; }
        public string? Country { get; set; }
        public string? Language { get; set; }
        public DateTime? RoyalAssent { get; set; }
        public DateTime? TableInParliament { get; set; }
        public string? Number { get; set; }
        public string? Title { get; set; }
        public DateTime? InForceFrom { get; set; }
        public DateTime? GazetteDate { get; set; }
        public string? VersionLabel { get; set; }
        public string? StateApplied { get; set; }
        public string? PrincipalActDfn { get; set; }
        public string? PrincipalActNo { get; set; }
        public string? PrincipalActTitle { get; set; }
        public Guid? ActSubjectsId { get; set; }
        public string? ExtractionStatusCode { get; set; }
        public Guid UpdatedBy { get; set; }
    }

    public sealed class UpdateSectionRequest
    {
        public string? SectionNo { get; set; }
        public string? SectionTitle { get; set; }
        public List<string> Paragraphs { get; set; } = new();
        public Guid UpdatedBy { get; set; }
    }

    public sealed class UpsertPreambleRequest
    {
        public Guid? LegislationPreambleId { get; set; }
        public int ParaOrder { get; set; }
        public string Content { get; set; } = string.Empty;
        public Guid UpdatedBy { get; set; }
    }

    public sealed class CreateActSubjectRequest
    {
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public int DisplayOrder { get; set; } = 99;
        public Guid UserId { get; set; }
    }

    public sealed record DashboardStatusCountDto(string StatusCode, string DisplayName, int Count);

    public sealed record DashboardUserActivityDto(
        Guid UserId,
        string FullName,
        string Email,
        string RoleName,
        int ActCount,
        int SectionCount,
        int SubsidiaryCount,
        DateTime? LastUploadAt);

    public sealed record UserDashboardDto(
        Guid CurrentUserId,
        string CurrentUserName,
        string CurrentUserRole,
        bool CanViewAllUsers,
        int MyTotalActs,
        int MyTotalSections,
        int MyTotalFiles,
        int MyPublishedCount,
        int MyNeedsReviewCount,
        List<DashboardStatusCountDto> MyStatusBreakdown,
        List<LegislationRecordSummaryDto> MyRecentActs,
        int SystemTotalActs,
        int SystemTotalSections,
        int SystemTotalFiles,
        List<DashboardStatusCountDto> SystemStatusBreakdown,
        List<DashboardUserActivityDto> UserActivities,
        List<LegislationRecordSummaryDto> SystemRecentActs,
        int MyPuaCount,
        int MyPubCount,
        List<SubsidiarySummaryDto> MyRecentSubsidiary,
        int SystemPuaCount,
        int SystemPubCount,
        List<SubsidiarySummaryDto> SystemRecentSubsidiary,
        int MyCaseLawCount,
        List<CaseJudgmentSummaryDto> MyRecentCaseLaw,
        int SystemCaseLawCount,
        List<CaseJudgmentSummaryDto> SystemRecentCaseLaw);

    public sealed record MySectionSummaryDto(
        Guid LegislationSectionId,
        Guid LegislationId,
        string? ActNumber,
        string? ActTitle,
        string? PartLabel,
        int SectionOrder,
        string? SectionNo,
        string? SectionTitle,
        int ParagraphCount,
        DateTime UpdatedAt);
}
