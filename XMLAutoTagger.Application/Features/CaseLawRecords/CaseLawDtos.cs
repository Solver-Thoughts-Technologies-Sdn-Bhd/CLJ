using System;
using System.Collections.Generic;
using XMLAutoTagger.Application.Features.LegalPdf.DTOs;

namespace XMLAutoTagger.Application.Features.CaseLawRecords
{
    public sealed class SaveCaseLawFromConversionRequest
    {
        public string? PublicationType { get; set; } // 'CLJU' | 'ILRU' | 'SMCU' | 'ARTICLE' | 'OTHER'
        public string OriginalFileName { get; set; } = string.Empty;
        public byte[] PdfBytes { get; set; } = Array.Empty<byte>();
        public string XmlContent { get; set; } = string.Empty;
        public string? TablesXml { get; set; }
        public string? PageTablesXml { get; set; }
        public int PageCount { get; set; }
        public LegalMetadataDto Metadata { get; set; } = new();
        public Guid UserId { get; set; }
        public bool IsScanned { get; set; }
        public string? OcrEngineName { get; set; }
        public string? OcrEngineVersion { get; set; }
    }

    public sealed record SaveCaseLawResult(
        Guid CaseJudgmentId,
        Guid DocumentFileId,
        string PublicationType,
        int VersionNumber,
        string StorageKey,
        string DocumentId,
        string Title,
        int PartyCount,
        int StructureCount,
        int TableCount);

    public sealed class CaseLawFilter
    {
        public string? Query { get; set; }
        public string? PublicationType { get; set; }
        public string? CourtId { get; set; }
        public Guid? JudgeId { get; set; }
        public string? JudgeName { get; set; }
        public Guid? JurisdictionId { get; set; }
        public string? Language { get; set; }
        public string? StatusCode { get; set; }
        public int? FromYear { get; set; }
        public int? ToYear { get; set; }
        public Guid? CreatedBy { get; set; }
        public int Limit { get; set; } = 100;
    }

    public sealed record CaseJudgmentSummaryDto(
        Guid CaseJudgmentId,
        string PublicationType,
        string? DocumentId,
        string? CaseNumber,
        string? CaseNumberDisplay,
        string? Title,
        string? CourtId,
        string? Court,
        string? TrialType,
        string? Judge,
        string? JudgmentDate,
        string? Language,
        int PageCount,
        int ExtractedTableCount,
        int VersionNumber,
        string? VersionLabel,
        bool NeedsReview,
        string? StatusCode,
        string? StatusName,
        string? OriginalFileName,
        int PartyCount,
        int StructureCount,
        Guid CreatedBy,
        string? CreatedByName,
        DateTime CreatedAt,
        DateTime UpdatedAt);

    public sealed record CasePartyDto(
        Guid CasePartyId,
        int PartyOrder,
        string PartyName,
        string? PartyRole,
        string? CompanyNumber,
        string? RegistrationLabel,
        string? Details);

    public sealed record CaseStructureDto(
        Guid CaseStructureId,
        int StructureOrder,
        string StructureType,
        string? StructureNumber,
        string? HeadingText,
        string? Content,
        int? PageNumber);

    public sealed record CaseExtractedTableDto(
        Guid CaseExtractedTableId,
        int TableOrder,
        int? PageNumber,
        string? TableTitle,
        int RowCount,
        int ColCount,
        string? TableHtml,
        string? TableXml);

    public sealed record CaseFileDto(
        Guid CaseDocumentFileId,
        string ExtractionStatusCode,
        string ExtractionStatusName,
        string OriginalFileName,
        string StorageKey,
        long? ByteCount,
        string? Sha256Hex,
        DateTime CreatedAt);

    public sealed record CaseJudgmentDetailDto(
        Guid CaseJudgmentId,
        string PublicationType,
        string? CourtId,
        string? DetectedCourtId,
        string? TrialType,
        string? ClassificationSource,
        bool NeedsReview,
        string? DocumentId,
        string? CaseNumber,
        string? CaseNumberDisplay,
        string? CaseNumberLabel,
        string? Title,
        string? Court,
        string? Country,
        string? Judge,
        string? JudgmentDate,
        string? Counsel,
        string? ActNumber,
        string? Language,
        string? HeaderLanguage,
        string? CounselLanguage,
        bool LanguageOverridden,
        bool IsMixedLanguage,
        decimal? DetectionConfidence,
        int PageCount,
        int ExtractedTableCount,
        int VersionNumber,
        string? VersionLabel,
        Guid CreatedBy,
        string? CreatedByName,
        DateTime CreatedAt,
        DateTime UpdatedAt,
        List<CasePartyDto> Parties,
        List<CaseStructureDto> Structures,
        List<CaseExtractedTableDto> ExtractedTables,
        List<CaseFileDto> Files);

    public sealed class UpdateCaseJudgmentMetadataRequest
    {
        public string? DocumentId { get; set; }
        public string? CaseNumber { get; set; }
        public string? CaseNumberDisplay { get; set; }
        public string? Title { get; set; }
        public string? Court { get; set; }
        public string? CourtId { get; set; }
        public string? TrialType { get; set; }
        public string? Judge { get; set; }
        public string? JudgmentDate { get; set; }
        public string? Counsel { get; set; }
        public string? Language { get; set; }
        public bool NeedsReview { get; set; }
        public Guid UpdatedBy { get; set; }
    }
}
