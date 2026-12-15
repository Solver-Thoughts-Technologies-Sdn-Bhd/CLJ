using System;
using System.Collections.Generic;
using XMLAutoTagger.Domain.Common;

namespace XMLAutoTagger.Domain.Entities.Legislation
{
    public class LegislationDocumentFile : BaseEntity
    {
        public Guid LegislationDocumentFileId { get; set; }
        public Guid LegislationId { get; set; }
        public Guid ExtractionStatusId { get; set; }
        public string OriginalFileName { get; set; } = string.Empty;
        public string StorageKey { get; set; } = string.Empty;
        public string MediaType { get; set; } = "application/pdf";
        public long? ByteCount { get; set; }
        public byte[]? Sha256Digest { get; set; }
        public bool Active { get; set; } = true;
        public DateTime? DeletedAt { get; set; }

        public LegislationRecord Legislation { get; set; } = null!;
        public ExtractionStatus ExtractionStatus { get; set; } = null!;
        public ScannedPdfDocument? ScannedDocument { get; set; }
    }

    public class ScannedPdfDocument : BaseEntity
    {
        public Guid ScannedPdfDocumentId { get; set; }
        public Guid LegislationDocumentFileId { get; set; }
        public Guid ExtractionStatusId { get; set; }
        public int? PhysicalPageCount { get; set; }
        public string? OcrEngineName { get; set; }
        public string? OcrEngineVersion { get; set; }
        public bool HasSearchableText { get; set; }
        public bool Active { get; set; } = true;
        public DateTime? DeletedAt { get; set; }

        public LegislationDocumentFile DocumentFile { get; set; } = null!;
        public ExtractionStatus ExtractionStatus { get; set; } = null!;
        public ICollection<ScannedPdfPage> Pages { get; set; } = new List<ScannedPdfPage>();
    }

    public class ScannedPdfPage : BaseEntity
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

        public ScannedPdfDocument ScannedDocument { get; set; } = null!;
    }
}
