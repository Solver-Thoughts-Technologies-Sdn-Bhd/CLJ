using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using XMLAutoTagger.Domain.Entities.CaseLaw;

namespace XMLAutoTagger.Infrastructure.Persistence.Configurations.CaseLaw
{
    public class CaseJudgmentConfiguration : IEntityTypeConfiguration<CaseJudgment>
    {
        public void Configure(EntityTypeBuilder<CaseJudgment> b)
        {
            b.ToTable("case_judgment", "caselaw");
            b.HasKey(x => x.CaseJudgmentId);
            b.Property(x => x.CaseJudgmentId).HasColumnName("case_judgment_id");
            b.Property(x => x.PublicationType).HasColumnName("publication_type").IsRequired();
            b.Property(x => x.CourtId).HasColumnName("court_id");
            b.Property(x => x.DetectedCourtId).HasColumnName("detected_court_id");
            b.Property(x => x.TrialType).HasColumnName("trial_type");
            b.Property(x => x.ClassificationSource).HasColumnName("classification_source");
            b.Property(x => x.NeedsReview).HasColumnName("needs_review");
            b.Property(x => x.DocumentId).HasColumnName("document_id");
            b.Property(x => x.CaseNumber).HasColumnName("case_number");
            b.Property(x => x.CaseNumberDisplay).HasColumnName("case_number_display");
            b.Property(x => x.CaseNumberLabel).HasColumnName("case_number_label");
            b.Property(x => x.Title).HasColumnName("title");
            b.Property(x => x.Court).HasColumnName("court");
            b.Property(x => x.Country).HasColumnName("country");
            b.Property(x => x.Judge).HasColumnName("judge");
            b.Property(x => x.JudgmentDate).HasColumnName("judgment_date");
            b.Property(x => x.Counsel).HasColumnName("counsel");
            b.Property(x => x.ActNumber).HasColumnName("act_number");
            b.Property(x => x.Language).HasColumnName("language");
            b.Property(x => x.HeaderLanguage).HasColumnName("header_language");
            b.Property(x => x.CounselLanguage).HasColumnName("counsel_language");
            b.Property(x => x.LanguageOverridden).HasColumnName("language_overridden");
            b.Property(x => x.IsMixedLanguage).HasColumnName("is_mixed_language");
            b.Property(x => x.DetectionConfidence).HasColumnName("detection_confidence").HasColumnType("numeric(5,4)");
            b.Property(x => x.PageCount).HasColumnName("page_count");
            b.Property(x => x.ExtractedTableCount).HasColumnName("extracted_table_count");
            b.Property(x => x.VersionNumber).HasColumnName("version_number");
            b.Property(x => x.VersionLabel).HasColumnName("version_label");
            b.Property(x => x.JurisdictionId).HasColumnName("jurisdiction_id");
            b.Property(x => x.FileCategoryId).HasColumnName("file_category_id");
            b.Property(x => x.FileTypeId).HasColumnName("file_type_id");
            b.Property(x => x.ActSubjectsId).HasColumnName("act_subjects_id");
            b.Property(x => x.Active).HasColumnName("active");
            b.Property(x => x.DeletedAt).HasColumnName("deleted_at");
            b.Property(x => x.CreatedAt).HasColumnName("created_at");
            b.Property(x => x.CreatedBy).HasColumnName("created_by");
            b.Property(x => x.UpdatedAt).HasColumnName("updated_at");
            b.Property(x => x.UpdatedBy).HasColumnName("updated_by");

            b.HasOne(x => x.Jurisdiction).WithMany().HasForeignKey(x => x.JurisdictionId);
            b.HasOne(x => x.FileCategory).WithMany().HasForeignKey(x => x.FileCategoryId);
            b.HasOne(x => x.FileType).WithMany().HasForeignKey(x => x.FileTypeId);
            b.HasOne(x => x.ActSubject).WithMany().HasForeignKey(x => x.ActSubjectsId);
        }
    }

    public class CasePartyConfiguration : IEntityTypeConfiguration<CaseParty>
    {
        public void Configure(EntityTypeBuilder<CaseParty> b)
        {
            b.ToTable("case_party", "caselaw");
            b.HasKey(x => x.CasePartyId);
            b.Property(x => x.CasePartyId).HasColumnName("case_party_id");
            b.Property(x => x.CaseJudgmentId).HasColumnName("case_judgment_id");
            b.Property(x => x.PartyOrder).HasColumnName("party_order");
            b.Property(x => x.PartyName).HasColumnName("party_name").IsRequired();
            b.Property(x => x.PartyRole).HasColumnName("party_role");
            b.Property(x => x.CompanyNumber).HasColumnName("company_number");
            b.Property(x => x.RegistrationLabel).HasColumnName("registration_label");
            b.Property(x => x.Details).HasColumnName("details");
            b.Property(x => x.Active).HasColumnName("active");
            b.Property(x => x.DeletedAt).HasColumnName("deleted_at");
            b.Property(x => x.CreatedAt).HasColumnName("created_at");
            b.Property(x => x.CreatedBy).HasColumnName("created_by");
            b.Property(x => x.UpdatedAt).HasColumnName("updated_at");
            b.Property(x => x.UpdatedBy).HasColumnName("updated_by");
            b.HasOne(x => x.CaseJudgment).WithMany(j => j.Parties).HasForeignKey(x => x.CaseJudgmentId);
        }
    }

    public class CaseStructureConfiguration : IEntityTypeConfiguration<CaseStructure>
    {
        public void Configure(EntityTypeBuilder<CaseStructure> b)
        {
            b.ToTable("case_structure", "caselaw");
            b.HasKey(x => x.CaseStructureId);
            b.Property(x => x.CaseStructureId).HasColumnName("case_structure_id");
            b.Property(x => x.CaseJudgmentId).HasColumnName("case_judgment_id");
            b.Property(x => x.StructureOrder).HasColumnName("structure_order");
            b.Property(x => x.StructureType).HasColumnName("structure_type").IsRequired();
            b.Property(x => x.StructureNumber).HasColumnName("structure_number");
            b.Property(x => x.HeadingText).HasColumnName("heading_text");
            b.Property(x => x.Content).HasColumnName("content");
            b.Property(x => x.PageNumber).HasColumnName("page_number");
            b.Property(x => x.Active).HasColumnName("active");
            b.Property(x => x.DeletedAt).HasColumnName("deleted_at");
            b.Property(x => x.CreatedAt).HasColumnName("created_at");
            b.Property(x => x.CreatedBy).HasColumnName("created_by");
            b.Property(x => x.UpdatedAt).HasColumnName("updated_at");
            b.Property(x => x.UpdatedBy).HasColumnName("updated_by");
            b.HasOne(x => x.CaseJudgment).WithMany(j => j.Structures).HasForeignKey(x => x.CaseJudgmentId);
        }
    }

    public class CaseExtractedTableConfiguration : IEntityTypeConfiguration<CaseExtractedTable>
    {
        public void Configure(EntityTypeBuilder<CaseExtractedTable> b)
        {
            b.ToTable("case_extracted_table", "caselaw");
            b.HasKey(x => x.CaseExtractedTableId);
            b.Property(x => x.CaseExtractedTableId).HasColumnName("case_extracted_table_id");
            b.Property(x => x.CaseJudgmentId).HasColumnName("case_judgment_id");
            b.Property(x => x.TableOrder).HasColumnName("table_order");
            b.Property(x => x.PageNumber).HasColumnName("page_number");
            b.Property(x => x.TableTitle).HasColumnName("table_title");
            b.Property(x => x.RowCount).HasColumnName("row_count");
            b.Property(x => x.ColCount).HasColumnName("col_count");
            b.Property(x => x.TableHtml).HasColumnName("table_html");
            b.Property(x => x.TableXml).HasColumnName("table_xml");
            b.Property(x => x.TableJson).HasColumnName("table_json").HasColumnType("jsonb");
            b.Property(x => x.Active).HasColumnName("active");
            b.Property(x => x.DeletedAt).HasColumnName("deleted_at");
            b.Property(x => x.CreatedAt).HasColumnName("created_at");
            b.Property(x => x.CreatedBy).HasColumnName("created_by");
            b.Property(x => x.UpdatedAt).HasColumnName("updated_at");
            b.Property(x => x.UpdatedBy).HasColumnName("updated_by");
            b.HasOne(x => x.CaseJudgment).WithMany(j => j.ExtractedTables).HasForeignKey(x => x.CaseJudgmentId);
        }
    }

    public class CaseDocumentFileConfiguration : IEntityTypeConfiguration<CaseDocumentFile>
    {
        public void Configure(EntityTypeBuilder<CaseDocumentFile> b)
        {
            b.ToTable("case_document_files", "caselaw");
            b.HasKey(x => x.CaseDocumentFileId);
            b.Property(x => x.CaseDocumentFileId).HasColumnName("case_document_file_id");
            b.Property(x => x.CaseJudgmentId).HasColumnName("case_judgment_id");
            b.Property(x => x.ExtractionStatusId).HasColumnName("extraction_status_id");
            b.Property(x => x.OriginalFileName).HasColumnName("original_file_name").IsRequired();
            b.Property(x => x.StorageKey).HasColumnName("storage_key").IsRequired();
            b.Property(x => x.MediaType).HasColumnName("media_type").IsRequired();
            b.Property(x => x.ByteCount).HasColumnName("byte_count");
            b.Property(x => x.Sha256Digest).HasColumnName("sha256_digest");
            b.Property(x => x.Active).HasColumnName("active");
            b.Property(x => x.DeletedAt).HasColumnName("deleted_at");
            b.Property(x => x.CreatedAt).HasColumnName("created_at");
            b.Property(x => x.CreatedBy).HasColumnName("created_by");
            b.Property(x => x.UpdatedAt).HasColumnName("updated_at");
            b.Property(x => x.UpdatedBy).HasColumnName("updated_by");
            b.HasOne(x => x.CaseJudgment).WithMany(j => j.DocumentFiles).HasForeignKey(x => x.CaseJudgmentId);
            b.HasOne(x => x.ExtractionStatus).WithMany().HasForeignKey(x => x.ExtractionStatusId);
        }
    }

    public class CaseScannedPdfDocumentConfiguration : IEntityTypeConfiguration<CaseScannedPdfDocument>
    {
        public void Configure(EntityTypeBuilder<CaseScannedPdfDocument> b)
        {
            b.ToTable("scanned_pdf_documents", "caselaw");
            b.HasKey(x => x.ScannedPdfDocumentId);
            b.Property(x => x.ScannedPdfDocumentId).HasColumnName("scanned_pdf_document_id");
            b.Property(x => x.CaseDocumentFileId).HasColumnName("case_document_file_id");
            b.Property(x => x.ExtractionStatusId).HasColumnName("extraction_status_id");
            b.Property(x => x.PhysicalPageCount).HasColumnName("physical_page_count");
            b.Property(x => x.OcrEngineName).HasColumnName("ocr_engine_name");
            b.Property(x => x.OcrEngineVersion).HasColumnName("ocr_engine_version");
            b.Property(x => x.HasSearchableText).HasColumnName("has_searchable_text");
            b.Property(x => x.Active).HasColumnName("active");
            b.Property(x => x.DeletedAt).HasColumnName("deleted_at");
            b.Property(x => x.CreatedAt).HasColumnName("created_at");
            b.Property(x => x.CreatedBy).HasColumnName("created_by");
            b.Property(x => x.UpdatedAt).HasColumnName("updated_at");
            b.Property(x => x.UpdatedBy).HasColumnName("updated_by");
            b.HasOne(x => x.DocumentFile).WithOne(f => f.ScannedDocument).HasForeignKey<CaseScannedPdfDocument>(x => x.CaseDocumentFileId);
            b.HasOne(x => x.ExtractionStatus).WithMany().HasForeignKey(x => x.ExtractionStatusId);
        }
    }

    public class CaseScannedPdfPageConfiguration : IEntityTypeConfiguration<CaseScannedPdfPage>
    {
        public void Configure(EntityTypeBuilder<CaseScannedPdfPage> b)
        {
            b.ToTable("scanned_pdf_pages", "caselaw");
            b.HasKey(x => x.ScannedPdfPageId);
            b.Property(x => x.ScannedPdfPageId).HasColumnName("scanned_pdf_page_id");
            b.Property(x => x.ScannedPdfDocumentId).HasColumnName("scanned_pdf_document_id");
            b.Property(x => x.PhysicalPageNumber).HasColumnName("physical_page_number");
            b.Property(x => x.ImageStorageKey).HasColumnName("image_storage_key");
            b.Property(x => x.OcrText).HasColumnName("ocr_text");
            b.Property(x => x.OcrConfidence).HasColumnName("ocr_confidence").HasColumnType("numeric(5,4)");
            b.Property(x => x.RequiresManualReview).HasColumnName("requires_manual_review");
            b.Property(x => x.Active).HasColumnName("active");
            b.Property(x => x.DeletedAt).HasColumnName("deleted_at");
            b.Property(x => x.CreatedAt).HasColumnName("created_at");
            b.Property(x => x.CreatedBy).HasColumnName("created_by");
            b.Property(x => x.UpdatedAt).HasColumnName("updated_at");
            b.Property(x => x.UpdatedBy).HasColumnName("updated_by");
            b.HasOne(x => x.ScannedDocument).WithMany(d => d.Pages).HasForeignKey(x => x.ScannedPdfDocumentId);
        }
    }
}
