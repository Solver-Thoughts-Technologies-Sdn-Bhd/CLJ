using System;
using System.Collections.Generic;
using XMLAutoTagger.Domain.Common;
using XMLAutoTagger.Domain.Entities.Legislation;

namespace XMLAutoTagger.Domain.Entities.CaseLaw
{
    public class CaseJudgment : BaseEntity
    {
        public Guid CaseJudgmentId { get; set; }
        public string PublicationType { get; set; } = "CLJU";
        public string? CourtId { get; set; }
        public string? DetectedCourtId { get; set; }
        public string? TrialType { get; set; }
        public string? ClassificationSource { get; set; }
        public bool NeedsReview { get; set; }

        public string? DocumentId { get; set; }
        public string? CaseNumber { get; set; }
        public string? CaseNumberDisplay { get; set; }
        public string? CaseNumberLabel { get; set; }
        public string? Title { get; set; }
        public string? Court { get; set; }
        public string? Country { get; set; } = "MALAYSIA";
        public string? Judge { get; set; }
        public string? JudgmentDate { get; set; }
        public string? Counsel { get; set; }
        public string? ActNumber { get; set; }

        public string? Language { get; set; }
        public string? HeaderLanguage { get; set; }
        public string? CounselLanguage { get; set; }
        public bool LanguageOverridden { get; set; }
        public bool IsMixedLanguage { get; set; }
        public decimal? DetectionConfidence { get; set; }

        public int PageCount { get; set; }
        public int ExtractedTableCount { get; set; }
        public int VersionNumber { get; set; } = 1;
        public string? VersionLabel { get; set; }

        public Guid? JurisdictionId { get; set; }
        public Guid? FileCategoryId { get; set; }
        public Guid? FileTypeId { get; set; }
        public Guid? ActSubjectsId { get; set; }

        public bool Active { get; set; } = true;
        public DateTime? DeletedAt { get; set; }

        public Jurisdiction? Jurisdiction { get; set; }
        public FileCategory? FileCategory { get; set; }
        public FileType? FileType { get; set; }
        public ActSubject? ActSubject { get; set; }

        public ICollection<CaseParty> Parties { get; set; } = new List<CaseParty>();
        public ICollection<CaseStructure> Structures { get; set; } = new List<CaseStructure>();
        public ICollection<CaseExtractedTable> ExtractedTables { get; set; } = new List<CaseExtractedTable>();
        public ICollection<CaseDocumentFile> DocumentFiles { get; set; } = new List<CaseDocumentFile>();
    }

    public class CaseParty : BaseEntity
    {
        public Guid CasePartyId { get; set; }
        public Guid CaseJudgmentId { get; set; }
        public int PartyOrder { get; set; }
        public string PartyName { get; set; } = string.Empty;
        public string? PartyRole { get; set; }
        public string? CompanyNumber { get; set; }
        public string? RegistrationLabel { get; set; }
        public string? Details { get; set; }
        public bool Active { get; set; } = true;
        public DateTime? DeletedAt { get; set; }

        public CaseJudgment CaseJudgment { get; set; } = null!;
    }

    public class CaseStructure : BaseEntity
    {
        public Guid CaseStructureId { get; set; }
        public Guid CaseJudgmentId { get; set; }
        public int StructureOrder { get; set; }
        public string StructureType { get; set; } = "PARAGRAPH";
        public string? StructureNumber { get; set; }
        public string? HeadingText { get; set; }
        public string? Content { get; set; }
        public int? PageNumber { get; set; }
        public bool Active { get; set; } = true;
        public DateTime? DeletedAt { get; set; }

        public CaseJudgment CaseJudgment { get; set; } = null!;
    }

    public class CaseExtractedTable : BaseEntity
    {
        public Guid CaseExtractedTableId { get; set; }
        public Guid CaseJudgmentId { get; set; }
        public int TableOrder { get; set; }
        public int? PageNumber { get; set; }
        public string? TableTitle { get; set; }
        public int RowCount { get; set; }
        public int ColCount { get; set; }
        public string? TableHtml { get; set; }
        public string? TableXml { get; set; }
        public string? TableJson { get; set; }
        public bool Active { get; set; } = true;
        public DateTime? DeletedAt { get; set; }

        public CaseJudgment CaseJudgment { get; set; } = null!;
    }

    public class CaseDocumentFile : BaseEntity
    {
        public Guid CaseDocumentFileId { get; set; }
        public Guid CaseJudgmentId { get; set; }
        public Guid ExtractionStatusId { get; set; }
        public string OriginalFileName { get; set; } = string.Empty;
        public string StorageKey { get; set; } = string.Empty;
        public string MediaType { get; set; } = "application/pdf";
        public long? ByteCount { get; set; }
        public byte[]? Sha256Digest { get; set; }
        public bool Active { get; set; } = true;
        public DateTime? DeletedAt { get; set; }

        public CaseJudgment CaseJudgment { get; set; } = null!;
        public ExtractionStatus ExtractionStatus { get; set; } = null!;
        public CaseScannedPdfDocument? ScannedDocument { get; set; }
    }

    public class CaseScannedPdfDocument : BaseEntity
    {
        public Guid ScannedPdfDocumentId { get; set; }
        public Guid CaseDocumentFileId { get; set; }
        public Guid ExtractionStatusId { get; set; }
        public int? PhysicalPageCount { get; set; }
        public string? OcrEngineName { get; set; }
        public string? OcrEngineVersion { get; set; }
        public bool HasSearchableText { get; set; }
        public bool Active { get; set; } = true;
        public DateTime? DeletedAt { get; set; }

        public CaseDocumentFile DocumentFile { get; set; } = null!;
        public ExtractionStatus ExtractionStatus { get; set; } = null!;
        public ICollection<CaseScannedPdfPage> Pages { get; set; } = new List<CaseScannedPdfPage>();
    }

    public class CaseScannedPdfPage : BaseEntity
    {
        public Guid ScannedPdfPageId { get; set; }
        public Guid ScannedPdfDocumentId { get; set; }
        public int PhysicalPageNumber { get; set; }
        public string? ImageStorageKey { get; set; }
        public string? OcrText { get; set; }
        public decimal? OcrConfidence { get; set; }
        public bool RequiresManualReview { get; set; } = true;
        public bool Active { get; set; } = true;
        public DateTime? DeletedAt { get; set; }

        public CaseScannedPdfDocument ScannedDocument { get; set; } = null!;
    }
}
