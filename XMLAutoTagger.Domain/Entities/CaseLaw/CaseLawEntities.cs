using System;
using System.Collections.Generic;
using XMLAutoTagger.Domain.Common;

namespace XMLAutoTagger.Domain.Entities.CaseLaw
{
    // =========================================================================
    // caselawlookup.* (4 shared lookup tables)
    // =========================================================================

    public class CaseLanguage : BaseEntity
    {
        public Guid LanguageId { get; set; }
        public string LanguageCode { get; set; } = string.Empty;
        public string LanguageName { get; set; } = string.Empty;
        public string XmlLanguageLabel { get; set; } = string.Empty;
        public int DisplayOrder { get; set; }
        public bool Active { get; set; } = true;
        public DateTime? DeletedAt { get; set; }
    }

    public class CaseCourt : BaseEntity
    {
        public Guid CourtId { get; set; }
        public string CourtCode { get; set; } = string.Empty;
        public string CourtName { get; set; } = string.Empty;
        public Guid? LanguageId { get; set; }
        public int DisplayOrder { get; set; }
        public bool Active { get; set; } = true;
        public DateTime? DeletedAt { get; set; }

        public CaseLanguage? Language { get; set; }
    }

    public class CasePartyRole : BaseEntity
    {
        public Guid PartyRoleId { get; set; }
        public string PartyRoleCode { get; set; } = string.Empty;
        public string PartyRoleName { get; set; } = string.Empty;
        public string? PartyRoleNameMs { get; set; }
        public int DisplayOrder { get; set; }
        public bool Active { get; set; } = true;
        public DateTime? DeletedAt { get; set; }
    }

    public class CaseJudgeLookup : BaseEntity
    {
        public Guid JudgeId { get; set; }
        public string JudgeName { get; set; } = string.Empty;
        public bool Active { get; set; } = true;
        public DateTime? DeletedAt { get; set; }
    }

    // =========================================================================
    // caselaw.* (11 unified case law tables for CLJU / ILRU / SMCU)
    // =========================================================================

    public class CaseNumberPrefixType : BaseEntity
    {
        public Guid CaseNumberPrefixTypeId { get; set; }
        public string CaseNumberPrefixTypeCode { get; set; } = string.Empty;
        public string CaseNumberPrefixTypeName { get; set; } = string.Empty;
        public string PrintedLabel { get; set; } = string.Empty;
        public Guid? LanguageId { get; set; }
        public int DisplayOrder { get; set; }
        public bool Active { get; set; } = true;
        public DateTime? DeletedAt { get; set; }

        public CaseLanguage? Language { get; set; }
    }

    public class JudgeDesignation : BaseEntity
    {
        public Guid JudgeDesignationId { get; set; }
        public string JudgeDesignationCode { get; set; } = string.Empty;
        public string JudgeDesignationName { get; set; } = string.Empty;
        public string? JudgeDesignationNameMs { get; set; }
        public string? SuffixEn { get; set; }
        public string? SuffixMs { get; set; }
        public int DisplayOrder { get; set; }
        public bool Active { get; set; } = true;
        public DateTime? DeletedAt { get; set; }
    }

    public class CaseStatus : BaseEntity
    {
        public Guid CaseStatusId { get; set; }
        public string CaseStatusCode { get; set; } = string.Empty;
        public string CaseStatusName { get; set; } = string.Empty;
        public int DisplayOrder { get; set; }
        public bool Active { get; set; } = true;
        public DateTime? DeletedAt { get; set; }
    }

    public class CaseRecord : BaseEntity
    {
        public Guid CaseId { get; set; }
        public Guid JurisdictionId { get; set; }
        public Guid LanguageId { get; set; }
        public Guid CaseStatusId { get; set; }
        public string PublicationType { get; set; } = "CLJU";
        public DateOnly? JudgementDate { get; set; }
        public bool Active { get; set; } = true;
        public DateTime? DeletedAt { get; set; }

        public CaseLanguage? Language { get; set; }
        public CaseStatus? Status { get; set; }
        public ICollection<CaseLanguageVariant> Variants { get; set; } = new List<CaseLanguageVariant>();
    }

    public class CaseLanguageVariant : BaseEntity
    {
        public Guid CaseLanguageVariantId { get; set; }
        public Guid CaseId { get; set; }
        public Guid LanguageId { get; set; }
        public Guid? CourtId { get; set; }
        public string? CitationNumber { get; set; }
        public string? CitationText { get; set; }
        public string? AwardNumber { get; set; }
        public string? PdfPath { get; set; }
        public string? XmlLanguageLabel { get; set; }
        public string? XmlCategoryRaw { get; set; }
        public string? XmlWebsiteListRaw { get; set; }
        public string? Country { get; set; }
        public string? JudgementDateRaw { get; set; }
        public string? DocumentReference { get; set; }
        public string CaseNumberRaw { get; set; } = string.Empty;
        public string CaseNumberValue { get; set; } = string.Empty;
        public string CaseNumberDisplay { get; set; } = string.Empty;
        public string CourtRawText { get; set; } = string.Empty;
        public string CourtNormalizedText { get; set; } = string.Empty;
        public string? StateRawText { get; set; }
        public string? DivisionText { get; set; }
        public string? CounselText { get; set; }
        public DateTime? SourceTimestamp { get; set; }
        public bool IsPrimary { get; set; }
        public bool Active { get; set; } = true;
        public DateTime? DeletedAt { get; set; }

        public CaseRecord? Case { get; set; }
        public CaseLanguage? Language { get; set; }
        public CaseCourt? Court { get; set; }
        public ICollection<CaseParty> Parties { get; set; } = new List<CaseParty>();
        public CaseTitle? Title { get; set; }
        public ICollection<CaseJudgeLink> Judges { get; set; } = new List<CaseJudgeLink>();
        public ICollection<CaseParagraph> Paragraphs { get; set; } = new List<CaseParagraph>();
        public ICollection<CaseDocumentFile> DocumentFiles { get; set; } = new List<CaseDocumentFile>();
        public ICollection<CaseExtractedTable> ExtractedTables { get; set; } = new List<CaseExtractedTable>();
    }

    public class CaseParty : BaseEntity
    {
        public Guid CasePartyId { get; set; }
        public Guid CaseLanguageVariantId { get; set; }
        public Guid PartyRoleId { get; set; }
        public string? PartyRoleRawText { get; set; }
        public string PartyName { get; set; } = string.Empty;
        public int PartyOrder { get; set; }
        public int RoleSequence { get; set; } = 1;
        public string? RegistrationLabelText { get; set; }
        public string? RegistrationNoText { get; set; }
        public bool Active { get; set; } = true;
        public DateTime? DeletedAt { get; set; }

        public CaseLanguageVariant? Variant { get; set; }
        public CasePartyRole? PartyRole { get; set; }
    }

    public class CaseTitle : BaseEntity
    {
        public Guid CaseTitleId { get; set; }
        public Guid CaseLanguageVariantId { get; set; }
        public string TitleText { get; set; } = string.Empty;
        public string? XmlTitleText { get; set; }
        public string TitleConnector { get; set; } = "v.";
        public string? AnorSuffixText { get; set; }
        public Guid LeadCasePartyId { get; set; }
        public Guid OpposingCasePartyId { get; set; }
        public int OpposingPartyCount { get; set; } = 1;
        public bool AnorApplied { get; set; }
        public bool Active { get; set; } = true;
        public DateTime? DeletedAt { get; set; }

        public CaseLanguageVariant? Variant { get; set; }
    }

    public class CaseJudgeLink : BaseEntity
    {
        public Guid CaseJudgeId { get; set; }
        public Guid CaseLanguageVariantId { get; set; }
        public Guid JudgeId { get; set; }
        public Guid JudgeDesignationId { get; set; }
        public string JudgeRawText { get; set; } = string.Empty;
        public string? JudgeSuffixText { get; set; }
        public string? CourtLocationText { get; set; }
        public int JudgeOrder { get; set; } = 1;
        public bool Active { get; set; } = true;
        public DateTime? DeletedAt { get; set; }

        public CaseLanguageVariant? Variant { get; set; }
        public CaseJudgeLookup? Judge { get; set; }
        public JudgeDesignation? Designation { get; set; }
    }

    public class CaseParagraph : BaseEntity
    {
        public Guid CaseParagraphId { get; set; }
        public Guid CaseLanguageVariantId { get; set; }
        public int ParagraphOrder { get; set; }
        public string? ParagraphNo { get; set; }
        public string ElementType { get; set; } = "P";
        public string Content { get; set; } = string.Empty;
        public bool Active { get; set; } = true;
        public DateTime? DeletedAt { get; set; }

        public CaseLanguageVariant? Variant { get; set; }
    }

    public class CaseDocumentFile : BaseEntity
    {
        public Guid CaseDocumentFileId { get; set; }
        public Guid CaseLanguageVariantId { get; set; }
        public Guid ExtractionStatusId { get; set; }
        public string OriginalFileName { get; set; } = string.Empty;
        public string? PdfStoragePath { get; set; }
        public string? XmlFileName { get; set; }
        public string? XmlContent { get; set; }
        public long ByteCount { get; set; }
        public bool Active { get; set; } = true;
        public DateTime? DeletedAt { get; set; }

        public CaseLanguageVariant? Variant { get; set; }
    }

    public class CaseExtractedTable : BaseEntity
    {
        public Guid CaseExtractedTableId { get; set; }
        public Guid CaseLanguageVariantId { get; set; }
        public int PageNumber { get; set; }
        public int TableOrder { get; set; } = 1;
        public string TableHtml { get; set; } = string.Empty;
        public int RowCount { get; set; }
        public int ColCount { get; set; }
        public bool Active { get; set; } = true;
        public DateTime? DeletedAt { get; set; }

        public CaseLanguageVariant? Variant { get; set; }
    }
}
