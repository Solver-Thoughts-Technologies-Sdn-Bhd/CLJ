using System;
using System.Collections.Generic;
using XMLAutoTagger.Domain.Common;
using XMLAutoTagger.Domain.Entities.Legislation;

namespace XMLAutoTagger.Domain.Entities.Subsidiary
{
    public class SubsidiaryLegislation : BaseEntity
    {
        public Guid SubsidiaryLegislationId { get; set; }
        public string PuKind { get; set; } = "PUA";
        public string LegislationLevel { get; set; } = "FEDERALPUA";
        public string? WebsiteList { get; set; }
        public string? LegislationType { get; set; }
        public string? LegislationSubject { get; set; }
        public string? LegislationCategory { get; set; }
        public string? Country { get; set; } = "MALAYSIA";
        public string? Language { get; set; }
        public string? Number { get; set; }
        public string? Title { get; set; }
        public string? PrincipalActNo { get; set; }
        public string? PrincipalActTitle { get; set; }
        public Guid? PrincipalLegislationId { get; set; }
        public DateTime? InForceFrom { get; set; }
        public DateTime? GazetteDate { get; set; }
        public DateTime? MadeDate { get; set; }
        public string? Signatory { get; set; }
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

        public ICollection<SubsidiaryPreamble> Preambles { get; set; } = new List<SubsidiaryPreamble>();
        public ICollection<SubsidiarySection> Sections { get; set; } = new List<SubsidiarySection>();
        public ICollection<SubsidiarySchedule> Schedules { get; set; } = new List<SubsidiarySchedule>();
        public ICollection<SubsidiaryDocumentFile> DocumentFiles { get; set; } = new List<SubsidiaryDocumentFile>();
    }

    public class SubsidiaryPreamble : BaseEntity
    {
        public Guid SubsidiaryPreambleId { get; set; }
        public Guid SubsidiaryLegislationId { get; set; }
        public int ParaOrder { get; set; }
        public string? Content { get; set; }
        public bool Active { get; set; } = true;
        public DateTime? DeletedAt { get; set; }

        public SubsidiaryLegislation SubsidiaryLegislation { get; set; } = null!;
    }

    public class SubsidiarySection : BaseEntity
    {
        public Guid SubsidiarySectionId { get; set; }
        public Guid SubsidiaryLegislationId { get; set; }
        public int SectionOrder { get; set; }
        public string? SectionNo { get; set; }
        public string? SectionTitle { get; set; }
        public bool Active { get; set; } = true;
        public DateTime? DeletedAt { get; set; }

        public SubsidiaryLegislation SubsidiaryLegislation { get; set; } = null!;
        public ICollection<SubsidiarySectionPara> Paragraphs { get; set; } = new List<SubsidiarySectionPara>();
    }

    public class SubsidiarySectionPara : BaseEntity
    {
        public Guid SubsidiarySectionParaId { get; set; }
        public Guid SubsidiarySectionId { get; set; }
        public int ParaOrder { get; set; }
        public string? Content { get; set; }
        public bool Active { get; set; } = true;
        public DateTime? DeletedAt { get; set; }

        public SubsidiarySection SubsidiarySection { get; set; } = null!;
    }

    public class SubsidiarySchedule : BaseEntity
    {
        public Guid SubsidiaryScheduleId { get; set; }
        public Guid SubsidiaryLegislationId { get; set; }
        public int ScheduleOrder { get; set; }
        public string ScheduleType { get; set; } = "SCHEDULE";
        public string? ScheduleLabel { get; set; }
        public string? ScheduleTitle { get; set; }
        public string? ContentText { get; set; }
        public string? ContentHtml { get; set; }
        public bool Active { get; set; } = true;
        public DateTime? DeletedAt { get; set; }

        public SubsidiaryLegislation SubsidiaryLegislation { get; set; } = null!;
        public ICollection<SubsidiaryScheduleTable> Tables { get; set; } = new List<SubsidiaryScheduleTable>();
    }

    public class SubsidiaryScheduleTable : BaseEntity
    {
        public Guid SubsidiaryScheduleTableId { get; set; }
        public Guid SubsidiaryScheduleId { get; set; }
        public int TableOrder { get; set; }
        public string? TableTitle { get; set; }
        public int RowCount { get; set; }
        public int ColCount { get; set; }
        public string? TableHtml { get; set; }
        public string? TableJson { get; set; }
        public bool Active { get; set; } = true;
        public DateTime? DeletedAt { get; set; }

        public SubsidiarySchedule SubsidiarySchedule { get; set; } = null!;
    }

    public class SubsidiaryDocumentFile : BaseEntity
    {
        public Guid SubsidiaryDocumentFileId { get; set; }
        public Guid SubsidiaryLegislationId { get; set; }
        public Guid ExtractionStatusId { get; set; }
        public string OriginalFileName { get; set; } = string.Empty;
        public string StorageKey { get; set; } = string.Empty;
        public string MediaType { get; set; } = "application/pdf";
        public long? ByteCount { get; set; }
        public byte[]? Sha256Digest { get; set; }
        public bool Active { get; set; } = true;
        public DateTime? DeletedAt { get; set; }

        public SubsidiaryLegislation SubsidiaryLegislation { get; set; } = null!;
        public ExtractionStatus ExtractionStatus { get; set; } = null!;
        public SubsidiaryScannedPdfDocument? ScannedDocument { get; set; }
    }

    public class SubsidiaryScannedPdfDocument : BaseEntity
    {
        public Guid ScannedPdfDocumentId { get; set; }
        public Guid SubsidiaryDocumentFileId { get; set; }
        public Guid ExtractionStatusId { get; set; }
        public int? PhysicalPageCount { get; set; }
        public string? OcrEngineName { get; set; }
        public string? OcrEngineVersion { get; set; }
        public bool HasSearchableText { get; set; }
        public bool Active { get; set; } = true;
        public DateTime? DeletedAt { get; set; }

        public SubsidiaryDocumentFile DocumentFile { get; set; } = null!;
        public ExtractionStatus ExtractionStatus { get; set; } = null!;
        public ICollection<SubsidiaryScannedPdfPage> Pages { get; set; } = new List<SubsidiaryScannedPdfPage>();
    }

    public class SubsidiaryScannedPdfPage : BaseEntity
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

        public SubsidiaryScannedPdfDocument ScannedDocument { get; set; } = null!;
    }
}
