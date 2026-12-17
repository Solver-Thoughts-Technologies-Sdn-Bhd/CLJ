using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using XMLAutoTagger.Domain.Entities.CaseLaw;

namespace XMLAutoTagger.Infrastructure.Persistence.Configurations.CaseLaw
{
    public class CaseLanguageConfiguration : IEntityTypeConfiguration<CaseLanguage>
    {
        public void Configure(EntityTypeBuilder<CaseLanguage> b)
        {
            b.ToTable("languages", "caselawlookup");
            b.HasKey(x => x.LanguageId);
            b.Property(x => x.LanguageId).HasColumnName("language_id");
            b.Property(x => x.LanguageCode).HasColumnName("language_code").IsRequired();
            b.Property(x => x.LanguageName).HasColumnName("language_name").IsRequired();
            b.Property(x => x.XmlLanguageLabel).HasColumnName("xml_language_label").IsRequired();
            b.Property(x => x.DisplayOrder).HasColumnName("display_order");
            b.Property(x => x.Active).HasColumnName("active");
            b.Property(x => x.DeletedAt).HasColumnName("deleted_at");
            b.Property(x => x.CreatedAt).HasColumnName("created_at");
            b.Property(x => x.CreatedBy).HasColumnName("created_by");
            b.Property(x => x.UpdatedAt).HasColumnName("updated_at");
            b.Property(x => x.UpdatedBy).HasColumnName("updated_by");
        }
    }

    public class CaseCourtConfiguration : IEntityTypeConfiguration<CaseCourt>
    {
        public void Configure(EntityTypeBuilder<CaseCourt> b)
        {
            b.ToTable("courts", "caselawlookup");
            b.HasKey(x => x.CourtId);
            b.Property(x => x.CourtId).HasColumnName("court_id");
            b.Property(x => x.CourtCode).HasColumnName("court_code").IsRequired();
            b.Property(x => x.CourtName).HasColumnName("court_name").IsRequired();
            b.Property(x => x.LanguageId).HasColumnName("language_id");
            b.Property(x => x.DisplayOrder).HasColumnName("display_order");
            b.Property(x => x.Active).HasColumnName("active");
            b.Property(x => x.DeletedAt).HasColumnName("deleted_at");
            b.Property(x => x.CreatedAt).HasColumnName("created_at");
            b.Property(x => x.CreatedBy).HasColumnName("created_by");
            b.Property(x => x.UpdatedAt).HasColumnName("updated_at");
            b.Property(x => x.UpdatedBy).HasColumnName("updated_by");
            b.HasOne(x => x.Language).WithMany().HasForeignKey(x => x.LanguageId);
        }
    }

    public class CasePartyRoleConfiguration : IEntityTypeConfiguration<CasePartyRole>
    {
        public void Configure(EntityTypeBuilder<CasePartyRole> b)
        {
            b.ToTable("party_roles", "caselawlookup");
            b.HasKey(x => x.PartyRoleId);
            b.Property(x => x.PartyRoleId).HasColumnName("party_role_id");
            b.Property(x => x.PartyRoleCode).HasColumnName("party_role_code").IsRequired();
            b.Property(x => x.PartyRoleName).HasColumnName("party_role_name").IsRequired();
            b.Property(x => x.PartyRoleNameMs).HasColumnName("party_role_name_ms");
            b.Property(x => x.DisplayOrder).HasColumnName("display_order");
            b.Property(x => x.Active).HasColumnName("active");
            b.Property(x => x.DeletedAt).HasColumnName("deleted_at");
            b.Property(x => x.CreatedAt).HasColumnName("created_at");
            b.Property(x => x.CreatedBy).HasColumnName("created_by");
            b.Property(x => x.UpdatedAt).HasColumnName("updated_at");
            b.Property(x => x.UpdatedBy).HasColumnName("updated_by");
        }
    }

    public class CaseJudgeLookupConfiguration : IEntityTypeConfiguration<CaseJudgeLookup>
    {
        public void Configure(EntityTypeBuilder<CaseJudgeLookup> b)
        {
            b.ToTable("judges", "caselawlookup");
            b.HasKey(x => x.JudgeId);
            b.Property(x => x.JudgeId).HasColumnName("judge_id");
            b.Property(x => x.JudgeName).HasColumnName("judge_name").IsRequired();
            b.Property(x => x.Active).HasColumnName("active");
            b.Property(x => x.DeletedAt).HasColumnName("deleted_at");
            b.Property(x => x.CreatedAt).HasColumnName("created_at");
            b.Property(x => x.CreatedBy).HasColumnName("created_by");
            b.Property(x => x.UpdatedAt).HasColumnName("updated_at");
            b.Property(x => x.UpdatedBy).HasColumnName("updated_by");
        }
    }

    public class CaseNumberPrefixTypeConfiguration : IEntityTypeConfiguration<CaseNumberPrefixType>
    {
        public void Configure(EntityTypeBuilder<CaseNumberPrefixType> b)
        {
            b.ToTable("case_number_prefix_types", "caselaw");
            b.HasKey(x => x.CaseNumberPrefixTypeId);
            b.Property(x => x.CaseNumberPrefixTypeId).HasColumnName("case_number_prefix_type_id");
            b.Property(x => x.CaseNumberPrefixTypeCode).HasColumnName("case_number_prefix_type_code").IsRequired();
            b.Property(x => x.CaseNumberPrefixTypeName).HasColumnName("case_number_prefix_type_name").IsRequired();
            b.Property(x => x.PrintedLabel).HasColumnName("printed_label").IsRequired();
            b.Property(x => x.LanguageId).HasColumnName("language_id");
            b.Property(x => x.DisplayOrder).HasColumnName("display_order");
            b.Property(x => x.Active).HasColumnName("active");
            b.Property(x => x.DeletedAt).HasColumnName("deleted_at");
            b.Property(x => x.CreatedAt).HasColumnName("created_at");
            b.Property(x => x.CreatedBy).HasColumnName("created_by");
            b.Property(x => x.UpdatedAt).HasColumnName("updated_at");
            b.Property(x => x.UpdatedBy).HasColumnName("updated_by");
            b.HasOne(x => x.Language).WithMany().HasForeignKey(x => x.LanguageId);
        }
    }

    public class JudgeDesignationConfiguration : IEntityTypeConfiguration<JudgeDesignation>
    {
        public void Configure(EntityTypeBuilder<JudgeDesignation> b)
        {
            b.ToTable("judge_designations", "caselaw");
            b.HasKey(x => x.JudgeDesignationId);
            b.Property(x => x.JudgeDesignationId).HasColumnName("judge_designation_id");
            b.Property(x => x.JudgeDesignationCode).HasColumnName("judge_designation_code").IsRequired();
            b.Property(x => x.JudgeDesignationName).HasColumnName("judge_designation_name").IsRequired();
            b.Property(x => x.JudgeDesignationNameMs).HasColumnName("judge_designation_name_ms");
            b.Property(x => x.SuffixEn).HasColumnName("suffix_en");
            b.Property(x => x.SuffixMs).HasColumnName("suffix_ms");
            b.Property(x => x.DisplayOrder).HasColumnName("display_order");
            b.Property(x => x.Active).HasColumnName("active");
            b.Property(x => x.DeletedAt).HasColumnName("deleted_at");
            b.Property(x => x.CreatedAt).HasColumnName("created_at");
            b.Property(x => x.CreatedBy).HasColumnName("created_by");
            b.Property(x => x.UpdatedAt).HasColumnName("updated_at");
            b.Property(x => x.UpdatedBy).HasColumnName("updated_by");
        }
    }

    public class CaseStatusConfiguration : IEntityTypeConfiguration<CaseStatus>
    {
        public void Configure(EntityTypeBuilder<CaseStatus> b)
        {
            b.ToTable("case_status", "caselaw");
            b.HasKey(x => x.CaseStatusId);
            b.Property(x => x.CaseStatusId).HasColumnName("case_status_id");
            b.Property(x => x.CaseStatusCode).HasColumnName("case_status_code").IsRequired();
            b.Property(x => x.CaseStatusName).HasColumnName("case_status_name").IsRequired();
            b.Property(x => x.DisplayOrder).HasColumnName("display_order");
            b.Property(x => x.Active).HasColumnName("active");
            b.Property(x => x.DeletedAt).HasColumnName("deleted_at");
            b.Property(x => x.CreatedAt).HasColumnName("created_at");
            b.Property(x => x.CreatedBy).HasColumnName("created_by");
            b.Property(x => x.UpdatedAt).HasColumnName("updated_at");
            b.Property(x => x.UpdatedBy).HasColumnName("updated_by");
        }
    }

    public class CaseRecordConfiguration : IEntityTypeConfiguration<CaseRecord>
    {
        public void Configure(EntityTypeBuilder<CaseRecord> b)
        {
            b.ToTable("cases", "caselaw");
            b.HasKey(x => x.CaseId);
            b.Property(x => x.CaseId).HasColumnName("case_id");
            b.Property(x => x.JurisdictionId).HasColumnName("jurisdiction_id");
            b.Property(x => x.LanguageId).HasColumnName("language_id");
            b.Property(x => x.CaseStatusId).HasColumnName("case_status_id");
            b.Property(x => x.PublicationType).HasColumnName("publication_type").IsRequired();
            b.Property(x => x.JudgementDate).HasColumnName("judgement_date");
            b.Property(x => x.Active).HasColumnName("active");
            b.Property(x => x.DeletedAt).HasColumnName("deleted_at");
            b.Property(x => x.CreatedAt).HasColumnName("created_at");
            b.Property(x => x.CreatedBy).HasColumnName("created_by");
            b.Property(x => x.UpdatedAt).HasColumnName("updated_at");
            b.Property(x => x.UpdatedBy).HasColumnName("updated_by");

            b.HasOne(x => x.Language).WithMany().HasForeignKey(x => x.LanguageId);
            b.HasOne(x => x.Status).WithMany().HasForeignKey(x => x.CaseStatusId);
        }
    }

    public class CaseLanguageVariantConfiguration : IEntityTypeConfiguration<CaseLanguageVariant>
    {
        public void Configure(EntityTypeBuilder<CaseLanguageVariant> b)
        {
            b.ToTable("case_language_variants", "caselaw");
            b.HasKey(x => x.CaseLanguageVariantId);
            b.Property(x => x.CaseLanguageVariantId).HasColumnName("case_language_variant_id");
            b.Property(x => x.CaseId).HasColumnName("case_id");
            b.Property(x => x.LanguageId).HasColumnName("language_id");
            b.Property(x => x.CourtId).HasColumnName("court_id");
            b.Property(x => x.CitationNumber).HasColumnName("citation_number");
            b.Property(x => x.CitationText).HasColumnName("citation_text");
            b.Property(x => x.AwardNumber).HasColumnName("award_number");
            b.Property(x => x.PdfPath).HasColumnName("pdf_path");
            b.Property(x => x.XmlLanguageLabel).HasColumnName("xml_language_label");
            b.Property(x => x.XmlCategoryRaw).HasColumnName("xml_category_raw");
            b.Property(x => x.XmlWebsiteListRaw).HasColumnName("xml_website_list_raw");
            b.Property(x => x.Country).HasColumnName("country");
            b.Property(x => x.JudgementDateRaw).HasColumnName("judgement_date_raw");
            b.Property(x => x.DocumentReference).HasColumnName("document_reference");
            b.Property(x => x.CaseNumberRaw).HasColumnName("case_number_raw").IsRequired();
            b.Property(x => x.CaseNumberValue).HasColumnName("case_number_value").IsRequired();
            b.Property(x => x.CaseNumberDisplay).HasColumnName("case_number_display").IsRequired();
            b.Property(x => x.CourtRawText).HasColumnName("court_raw_text").IsRequired();
            b.Property(x => x.CourtNormalizedText).HasColumnName("court_normalized_text").IsRequired();
            b.Property(x => x.StateRawText).HasColumnName("state_raw_text");
            b.Property(x => x.DivisionText).HasColumnName("division_text");
            b.Property(x => x.CounselText).HasColumnName("counsel_text");
            b.Property(x => x.SourceTimestamp).HasColumnName("source_timestamp");
            b.Property(x => x.IsPrimary).HasColumnName("is_primary");
            b.Property(x => x.Active).HasColumnName("active");
            b.Property(x => x.DeletedAt).HasColumnName("deleted_at");
            b.Property(x => x.CreatedAt).HasColumnName("created_at");
            b.Property(x => x.CreatedBy).HasColumnName("created_by");
            b.Property(x => x.UpdatedAt).HasColumnName("updated_at");
            b.Property(x => x.UpdatedBy).HasColumnName("updated_by");

            b.HasOne(x => x.Case).WithMany(c => c.Variants).HasForeignKey(x => x.CaseId);
            b.HasOne(x => x.Language).WithMany().HasForeignKey(x => x.LanguageId);
            b.HasOne(x => x.Court).WithMany().HasForeignKey(x => x.CourtId);
        }
    }

    public class CasePartyConfiguration : IEntityTypeConfiguration<CaseParty>
    {
        public void Configure(EntityTypeBuilder<CaseParty> b)
        {
            b.ToTable("case_parties", "caselaw");
            b.HasKey(x => x.CasePartyId);
            b.Property(x => x.CasePartyId).HasColumnName("case_party_id");
            b.Property(x => x.CaseLanguageVariantId).HasColumnName("case_language_variant_id");
            b.Property(x => x.PartyRoleId).HasColumnName("party_role_id");
            b.Property(x => x.PartyRoleRawText).HasColumnName("party_role_raw_text");
            b.Property(x => x.PartyName).HasColumnName("party_name").IsRequired();
            b.Property(x => x.PartyOrder).HasColumnName("party_order");
            b.Property(x => x.RoleSequence).HasColumnName("role_sequence");
            b.Property(x => x.RegistrationLabelText).HasColumnName("registration_label_text");
            b.Property(x => x.RegistrationNoText).HasColumnName("registration_no_text");
            b.Property(x => x.Active).HasColumnName("active");
            b.Property(x => x.DeletedAt).HasColumnName("deleted_at");
            b.Property(x => x.CreatedAt).HasColumnName("created_at");
            b.Property(x => x.CreatedBy).HasColumnName("created_by");
            b.Property(x => x.UpdatedAt).HasColumnName("updated_at");
            b.Property(x => x.UpdatedBy).HasColumnName("updated_by");

            b.HasOne(x => x.Variant).WithMany(v => v.Parties).HasForeignKey(x => x.CaseLanguageVariantId);
            b.HasOne(x => x.PartyRole).WithMany().HasForeignKey(x => x.PartyRoleId);
        }
    }

    public class CaseTitleConfiguration : IEntityTypeConfiguration<CaseTitle>
    {
        public void Configure(EntityTypeBuilder<CaseTitle> b)
        {
            b.ToTable("case_titles", "caselaw");
            b.HasKey(x => x.CaseTitleId);
            b.Property(x => x.CaseTitleId).HasColumnName("case_title_id");
            b.Property(x => x.CaseLanguageVariantId).HasColumnName("case_language_variant_id");
            b.Property(x => x.TitleText).HasColumnName("title_text").IsRequired();
            b.Property(x => x.XmlTitleText).HasColumnName("xml_title_text");
            b.Property(x => x.TitleConnector).HasColumnName("title_connector").IsRequired();
            b.Property(x => x.AnorSuffixText).HasColumnName("anor_suffix_text");
            b.Property(x => x.LeadCasePartyId).HasColumnName("lead_case_party_id");
            b.Property(x => x.OpposingCasePartyId).HasColumnName("opposing_case_party_id");
            b.Property(x => x.OpposingPartyCount).HasColumnName("opposing_party_count");
            b.Property(x => x.AnorApplied).HasColumnName("anor_applied");
            b.Property(x => x.Active).HasColumnName("active");
            b.Property(x => x.DeletedAt).HasColumnName("deleted_at");
            b.Property(x => x.CreatedAt).HasColumnName("created_at");
            b.Property(x => x.CreatedBy).HasColumnName("created_by");
            b.Property(x => x.UpdatedAt).HasColumnName("updated_at");
            b.Property(x => x.UpdatedBy).HasColumnName("updated_by");

            b.HasOne(x => x.Variant).WithOne(v => v.Title).HasForeignKey<CaseTitle>(x => x.CaseLanguageVariantId);
        }
    }

    public class CaseJudgeLinkConfiguration : IEntityTypeConfiguration<CaseJudgeLink>
    {
        public void Configure(EntityTypeBuilder<CaseJudgeLink> b)
        {
            b.ToTable("case_judges", "caselaw");
            b.HasKey(x => x.CaseJudgeId);
            b.Property(x => x.CaseJudgeId).HasColumnName("case_judge_id");
            b.Property(x => x.CaseLanguageVariantId).HasColumnName("case_language_variant_id");
            b.Property(x => x.JudgeId).HasColumnName("judge_id");
            b.Property(x => x.JudgeDesignationId).HasColumnName("judge_designation_id");
            b.Property(x => x.JudgeRawText).HasColumnName("judge_raw_text").IsRequired();
            b.Property(x => x.JudgeSuffixText).HasColumnName("judge_suffix_text");
            b.Property(x => x.CourtLocationText).HasColumnName("court_location_text");
            b.Property(x => x.JudgeOrder).HasColumnName("judge_order");
            b.Property(x => x.Active).HasColumnName("active");
            b.Property(x => x.DeletedAt).HasColumnName("deleted_at");
            b.Property(x => x.CreatedAt).HasColumnName("created_at");
            b.Property(x => x.CreatedBy).HasColumnName("created_by");
            b.Property(x => x.UpdatedAt).HasColumnName("updated_at");
            b.Property(x => x.UpdatedBy).HasColumnName("updated_by");

            b.HasOne(x => x.Variant).WithMany(v => v.Judges).HasForeignKey(x => x.CaseLanguageVariantId);
            b.HasOne(x => x.Judge).WithMany().HasForeignKey(x => x.JudgeId);
            b.HasOne(x => x.Designation).WithMany().HasForeignKey(x => x.JudgeDesignationId);
        }
    }

    public class CaseParagraphConfiguration : IEntityTypeConfiguration<CaseParagraph>
    {
        public void Configure(EntityTypeBuilder<CaseParagraph> b)
        {
            b.ToTable("case_paragraphs", "caselaw");
            b.HasKey(x => x.CaseParagraphId);
            b.Property(x => x.CaseParagraphId).HasColumnName("case_paragraph_id");
            b.Property(x => x.CaseLanguageVariantId).HasColumnName("case_language_variant_id");
            b.Property(x => x.ParagraphOrder).HasColumnName("paragraph_order");
            b.Property(x => x.ParagraphNo).HasColumnName("paragraph_no");
            b.Property(x => x.ElementType).HasColumnName("element_type").IsRequired();
            b.Property(x => x.Content).HasColumnName("content").IsRequired();
            b.Property(x => x.Active).HasColumnName("active");
            b.Property(x => x.DeletedAt).HasColumnName("deleted_at");
            b.Property(x => x.CreatedAt).HasColumnName("created_at");
            b.Property(x => x.CreatedBy).HasColumnName("created_by");
            b.Property(x => x.UpdatedAt).HasColumnName("updated_at");
            b.Property(x => x.UpdatedBy).HasColumnName("updated_by");

            b.HasOne(x => x.Variant).WithMany(v => v.Paragraphs).HasForeignKey(x => x.CaseLanguageVariantId);
        }
    }

    public class CaseDocumentFileConfiguration : IEntityTypeConfiguration<CaseDocumentFile>
    {
        public void Configure(EntityTypeBuilder<CaseDocumentFile> b)
        {
            b.ToTable("case_document_files", "caselaw");
            b.HasKey(x => x.CaseDocumentFileId);
            b.Property(x => x.CaseDocumentFileId).HasColumnName("case_document_file_id");
            b.Property(x => x.CaseLanguageVariantId).HasColumnName("case_language_variant_id");
            b.Property(x => x.ExtractionStatusId).HasColumnName("extraction_status_id");
            b.Property(x => x.OriginalFileName).HasColumnName("original_file_name").IsRequired();
            b.Property(x => x.PdfStoragePath).HasColumnName("pdf_storage_path");
            b.Property(x => x.XmlFileName).HasColumnName("xml_file_name");
            b.Property(x => x.XmlContent).HasColumnName("xml_content");
            b.Property(x => x.ByteCount).HasColumnName("byte_count");
            b.Property(x => x.Active).HasColumnName("active");
            b.Property(x => x.DeletedAt).HasColumnName("deleted_at");
            b.Property(x => x.CreatedAt).HasColumnName("created_at");
            b.Property(x => x.CreatedBy).HasColumnName("created_by");
            b.Property(x => x.UpdatedAt).HasColumnName("updated_at");
            b.Property(x => x.UpdatedBy).HasColumnName("updated_by");

            b.HasOne(x => x.Variant).WithMany(v => v.DocumentFiles).HasForeignKey(x => x.CaseLanguageVariantId);
        }
    }

    public class CaseExtractedTableConfiguration : IEntityTypeConfiguration<CaseExtractedTable>
    {
        public void Configure(EntityTypeBuilder<CaseExtractedTable> b)
        {
            b.ToTable("case_extracted_tables", "caselaw");
            b.HasKey(x => x.CaseExtractedTableId);
            b.Property(x => x.CaseExtractedTableId).HasColumnName("case_extracted_table_id");
            b.Property(x => x.CaseLanguageVariantId).HasColumnName("case_language_variant_id");
            b.Property(x => x.PageNumber).HasColumnName("page_number");
            b.Property(x => x.TableOrder).HasColumnName("table_order");
            b.Property(x => x.TableHtml).HasColumnName("table_html").IsRequired();
            b.Property(x => x.RowCount).HasColumnName("row_count");
            b.Property(x => x.ColCount).HasColumnName("col_count");
            b.Property(x => x.Active).HasColumnName("active");
            b.Property(x => x.DeletedAt).HasColumnName("deleted_at");
            b.Property(x => x.CreatedAt).HasColumnName("created_at");
            b.Property(x => x.CreatedBy).HasColumnName("created_by");
            b.Property(x => x.UpdatedAt).HasColumnName("updated_at");
            b.Property(x => x.UpdatedBy).HasColumnName("updated_by");

            b.HasOne(x => x.Variant).WithMany(v => v.ExtractedTables).HasForeignKey(x => x.CaseLanguageVariantId);
        }
    }
}
