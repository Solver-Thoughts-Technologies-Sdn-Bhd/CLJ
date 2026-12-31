using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using XMLAutoTagger.Domain.Entities;
using XMLAutoTagger.Domain.Entities.Legislation;
using XMLAutoTagger.Domain.Entities.Subsidiary;
using XMLAutoTagger.Domain.Entities.CaseLaw;
using XMLAutoTagger.Domain.Entities.StateLegislation;

namespace XMLAutoTagger.Domain.Interfaces
{
    public interface IApplicationDbContext
    {
        DbSet<User> Users { get; }
        DbSet<Role> Roles { get; }
        DbSet<Department> Departments { get; }
        DbSet<Screen> Screens { get; }
        DbSet<MenuGroup> MenuGroups { get; }
        DbSet<RoleScreenPermission> RoleScreenPermissions { get; }
        DbSet<UserScreenOverride> UserScreenOverrides { get; }
        DbSet<UserCredential> UserCredentials { get; }
        DbSet<EmailSetting> EmailSettings { get; }
        DbSet<SmsSetting> SmsSettings { get; }
        DbSet<WhatsAppSetting> WhatsAppSettings { get; }
        DbSet<CommunicationEventItem> CommunicationEvents { get; }
        DbSet<AuditLog> AuditLogs { get; }

        // Legislation V2
        DbSet<Jurisdiction> Jurisdictions { get; }
        DbSet<FileCategory> FileCategories { get; }
        DbSet<FileType> FileTypes { get; }
        DbSet<ExtractionStatus> ExtractionStatuses { get; }
        DbSet<ActSubject> ActSubjects { get; }
        DbSet<LegislationRecord> LegislationRecords { get; }
        DbSet<LegislationPreamble> LegislationPreambles { get; }
        DbSet<LegislationPart> LegislationParts { get; }
        DbSet<LegislationSection> LegislationSections { get; }
        DbSet<LegislationSectionPara> LegislationSectionParas { get; }
        DbSet<LegislationDocumentFile> LegislationDocumentFiles { get; }
        DbSet<ScannedPdfDocument> ScannedPdfDocuments { get; }
        DbSet<ScannedPdfPage> ScannedPdfPages { get; }

        // Subsidiary (PU(A) / PU(B))
        DbSet<SubsidiaryLegislation> SubsidiaryLegislations { get; }
        DbSet<SubsidiaryPreamble> SubsidiaryPreambles { get; }
        DbSet<SubsidiarySection> SubsidiarySections { get; }
        DbSet<SubsidiarySectionPara> SubsidiarySectionParas { get; }
        DbSet<SubsidiarySchedule> SubsidiarySchedules { get; }
        DbSet<SubsidiaryScheduleTable> SubsidiaryScheduleTables { get; }
        DbSet<SubsidiaryDocumentFile> SubsidiaryDocumentFiles { get; }
        DbSet<SubsidiaryScannedPdfDocument> SubsidiaryScannedPdfDocuments { get; }
        DbSet<SubsidiaryScannedPdfPage> SubsidiaryScannedPdfPages { get; }

        // Case Law Lookups (caselawlookup.*)
        DbSet<CaseLanguage> CaseLanguages { get; }
        DbSet<CaseCourt> CaseCourts { get; }
        DbSet<CasePartyRole> CasePartyRoles { get; }
        DbSet<CaseJudgeLookup> CaseJudgeLookups { get; }

        // Case Law (caselaw.* — CLJU / ILRU / SMCU)
        DbSet<CaseNumberPrefixType> CaseNumberPrefixTypes { get; }
        DbSet<JudgeDesignation> JudgeDesignations { get; }
        DbSet<CaseStatus> CaseStatuses { get; }
        DbSet<CaseRecord> CaseRecords { get; }
        DbSet<CaseLanguageVariant> CaseLanguageVariants { get; }
        DbSet<CaseParty> CaseParties { get; }
        DbSet<CaseTitle> CaseTitles { get; }
        DbSet<CaseJudgeLink> CaseJudgeLinks { get; }
        DbSet<CaseParagraph> CaseParagraphs { get; }
        DbSet<CaseDocumentFile> CaseDocumentFiles { get; }
        DbSet<CaseExtractedTable> CaseExtractedTables { get; }

        // State Legislation (state.*)
        DbSet<StateDocumentFile> StateDocumentFiles { get; }
        DbSet<StateLegislationRecord> StateLegislationRecords { get; }
        DbSet<StatePreamble> StatePreambles { get; }
        DbSet<StateAmendment> StateAmendments { get; }
        DbSet<StateSubsidiary> StateSubsidiaries { get; }
        DbSet<StateSection> StateSections { get; }
        DbSet<StateParagraph> StateParagraphs { get; }
        DbSet<StateSchedule> StateSchedules { get; }
        DbSet<StateScheduleTable> StateScheduleTables { get; }
        DbSet<StateReviewHistory> StateReviewHistories { get; }

        Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
    }
}
