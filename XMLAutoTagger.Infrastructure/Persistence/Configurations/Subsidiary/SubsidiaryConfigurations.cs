using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using XMLAutoTagger.Domain.Entities.Subsidiary;

namespace XMLAutoTagger.Infrastructure.Persistence.Configurations.Subsidiary
{
    public class SubsidiaryLegislationConfiguration : IEntityTypeConfiguration<SubsidiaryLegislation>
    {
        public void Configure(EntityTypeBuilder<SubsidiaryLegislation> b)
        {
            b.ToTable("subsidiary_legislation", "subsidiary");
            b.HasKey(x => x.SubsidiaryLegislationId);
            b.Property(x => x.SubsidiaryLegislationId).HasColumnName("subsidiary_legislation_id");
            b.Property(x => x.PuKind).HasColumnName("pu_kind").IsRequired();
            b.Property(x => x.LegislationLevel).HasColumnName("legislation_level").IsRequired();
            b.Property(x => x.WebsiteList).HasColumnName("website_list");
            b.Property(x => x.LegislationType).HasColumnName("legislation_type");
            b.Property(x => x.LegislationSubject).HasColumnName("legislation_subject");
            b.Property(x => x.LegislationCategory).HasColumnName("legislation_category");
            b.Property(x => x.Country).HasColumnName("country");
            b.Property(x => x.Language).HasColumnName("language");
            b.Property(x => x.Number).HasColumnName("number");
            b.Property(x => x.Title).HasColumnName("title");
            b.Property(x => x.PrincipalActNo).HasColumnName("principal_act_no");
            b.Property(x => x.PrincipalActTitle).HasColumnName("principal_act_title");
            b.Property(x => x.PrincipalLegislationId).HasColumnName("principal_legislation_id");
            b.Property(x => x.InForceFrom).HasColumnName("in_force_from").HasColumnType("date");
            b.Property(x => x.GazetteDate).HasColumnName("gazette_date").HasColumnType("date");
            b.Property(x => x.MadeDate).HasColumnName("made_date").HasColumnType("date");
            b.Property(x => x.Signatory).HasColumnName("signatory");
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

    public class SubsidiaryPreambleConfiguration : IEntityTypeConfiguration<SubsidiaryPreamble>
    {
        public void Configure(EntityTypeBuilder<SubsidiaryPreamble> b)
        {
            b.ToTable("subsidiary_preamble", "subsidiary");
            b.HasKey(x => x.SubsidiaryPreambleId);
            b.Property(x => x.SubsidiaryPreambleId).HasColumnName("subsidiary_preamble_id");
            b.Property(x => x.SubsidiaryLegislationId).HasColumnName("subsidiary_legislation_id");
            b.Property(x => x.ParaOrder).HasColumnName("para_order");
            b.Property(x => x.Content).HasColumnName("content");
            b.Property(x => x.Active).HasColumnName("active");
            b.Property(x => x.DeletedAt).HasColumnName("deleted_at");
            b.Property(x => x.CreatedAt).HasColumnName("created_at");
            b.Property(x => x.CreatedBy).HasColumnName("created_by");
            b.Property(x => x.UpdatedAt).HasColumnName("updated_at");
            b.Property(x => x.UpdatedBy).HasColumnName("updated_by");
            b.HasOne(x => x.SubsidiaryLegislation).WithMany(l => l.Preambles).HasForeignKey(x => x.SubsidiaryLegislationId);
        }
    }

    public class SubsidiarySectionConfiguration : IEntityTypeConfiguration<SubsidiarySection>
    {
        public void Configure(EntityTypeBuilder<SubsidiarySection> b)
        {
            b.ToTable("subsidiary_section", "subsidiary");
            b.HasKey(x => x.SubsidiarySectionId);
            b.Property(x => x.SubsidiarySectionId).HasColumnName("subsidiary_section_id");
            b.Property(x => x.SubsidiaryLegislationId).HasColumnName("subsidiary_legislation_id");
            b.Property(x => x.SectionOrder).HasColumnName("section_order");
            b.Property(x => x.SectionNo).HasColumnName("section_no");
            b.Property(x => x.SectionTitle).HasColumnName("section_title");
            b.Property(x => x.Active).HasColumnName("active");
            b.Property(x => x.DeletedAt).HasColumnName("deleted_at");
            b.Property(x => x.CreatedAt).HasColumnName("created_at");
            b.Property(x => x.CreatedBy).HasColumnName("created_by");
            b.Property(x => x.UpdatedAt).HasColumnName("updated_at");
            b.Property(x => x.UpdatedBy).HasColumnName("updated_by");
            b.HasOne(x => x.SubsidiaryLegislation).WithMany(l => l.Sections).HasForeignKey(x => x.SubsidiaryLegislationId);
        }
    }

    public class SubsidiarySectionParaConfiguration : IEntityTypeConfiguration<SubsidiarySectionPara>
    {
        public void Configure(EntityTypeBuilder<SubsidiarySectionPara> b)
        {
            b.ToTable("subsidiary_section_para", "subsidiary");
            b.HasKey(x => x.SubsidiarySectionParaId);
            b.Property(x => x.SubsidiarySectionParaId).HasColumnName("subsidiary_section_para_id");
            b.Property(x => x.SubsidiarySectionId).HasColumnName("subsidiary_section_id");
            b.Property(x => x.ParaOrder).HasColumnName("para_order");
            b.Property(x => x.Content).HasColumnName("content");
            b.Property(x => x.Active).HasColumnName("active");
            b.Property(x => x.DeletedAt).HasColumnName("deleted_at");
            b.Property(x => x.CreatedAt).HasColumnName("created_at");
            b.Property(x => x.CreatedBy).HasColumnName("created_by");
            b.Property(x => x.UpdatedAt).HasColumnName("updated_at");
            b.Property(x => x.UpdatedBy).HasColumnName("updated_by");
            b.HasOne(x => x.SubsidiarySection).WithMany(s => s.Paragraphs).HasForeignKey(x => x.SubsidiarySectionId);
        }
    }

    public class SubsidiaryScheduleConfiguration : IEntityTypeConfiguration<SubsidiarySchedule>
    {
        public void Configure(EntityTypeBuilder<SubsidiarySchedule> b)
        {
            b.ToTable("subsidiary_schedule", "subsidiary");
            b.HasKey(x => x.SubsidiaryScheduleId);
            b.Property(x => x.SubsidiaryScheduleId).HasColumnName("subsidiary_schedule_id");
            b.Property(x => x.SubsidiaryLegislationId).HasColumnName("subsidiary_legislation_id");
            b.Property(x => x.ScheduleOrder).HasColumnName("schedule_order");
            b.Property(x => x.ScheduleType).HasColumnName("schedule_type").IsRequired();
            b.Property(x => x.ScheduleLabel).HasColumnName("schedule_label");
            b.Property(x => x.ScheduleTitle).HasColumnName("schedule_title");
            b.Property(x => x.ContentText).HasColumnName("content_text");
            b.Property(x => x.ContentHtml).HasColumnName("content_html");
            b.Property(x => x.Active).HasColumnName("active");
            b.Property(x => x.DeletedAt).HasColumnName("deleted_at");
            b.Property(x => x.CreatedAt).HasColumnName("created_at");
            b.Property(x => x.CreatedBy).HasColumnName("created_by");
            b.Property(x => x.UpdatedAt).HasColumnName("updated_at");
            b.Property(x => x.UpdatedBy).HasColumnName("updated_by");
            b.HasOne(x => x.SubsidiaryLegislation).WithMany(l => l.Schedules).HasForeignKey(x => x.SubsidiaryLegislationId);
        }
    }

    public class SubsidiaryScheduleTableConfiguration : IEntityTypeConfiguration<SubsidiaryScheduleTable>
    {
        public void Configure(EntityTypeBuilder<SubsidiaryScheduleTable> b)
        {
            b.ToTable("subsidiary_schedule_table", "subsidiary");
            b.HasKey(x => x.SubsidiaryScheduleTableId);
            b.Property(x => x.SubsidiaryScheduleTableId).HasColumnName("subsidiary_schedule_table_id");
            b.Property(x => x.SubsidiaryScheduleId).HasColumnName("subsidiary_schedule_id");
            b.Property(x => x.TableOrder).HasColumnName("table_order");
            b.Property(x => x.TableTitle).HasColumnName("table_title");
            b.Property(x => x.RowCount).HasColumnName("row_count");
            b.Property(x => x.ColCount).HasColumnName("col_count");
            b.Property(x => x.TableHtml).HasColumnName("table_html");
            b.Property(x => x.TableJson).HasColumnName("table_json").HasColumnType("jsonb");
            b.Property(x => x.Active).HasColumnName("active");
            b.Property(x => x.DeletedAt).HasColumnName("deleted_at");
            b.Property(x => x.CreatedAt).HasColumnName("created_at");
            b.Property(x => x.CreatedBy).HasColumnName("created_by");
            b.Property(x => x.UpdatedAt).HasColumnName("updated_at");
            b.Property(x => x.UpdatedBy).HasColumnName("updated_by");
            b.HasOne(x => x.SubsidiarySchedule).WithMany(s => s.Tables).HasForeignKey(x => x.SubsidiaryScheduleId);
        }
    }

    public class SubsidiaryDocumentFileConfiguration : IEntityTypeConfiguration<SubsidiaryDocumentFile>
    {
        public void Configure(EntityTypeBuilder<SubsidiaryDocumentFile> b)
        {
            b.ToTable("subsidiary_document_files", "subsidiary");
            b.HasKey(x => x.SubsidiaryDocumentFileId);
            b.Property(x => x.SubsidiaryDocumentFileId).HasColumnName("subsidiary_document_file_id");
            b.Property(x => x.SubsidiaryLegislationId).HasColumnName("subsidiary_legislation_id");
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
            b.HasOne(x => x.SubsidiaryLegislation).WithMany(l => l.DocumentFiles).HasForeignKey(x => x.SubsidiaryLegislationId);
            b.HasOne(x => x.ExtractionStatus).WithMany().HasForeignKey(x => x.ExtractionStatusId);
        }
    }

    public class SubsidiaryScannedPdfDocumentConfiguration : IEntityTypeConfiguration<SubsidiaryScannedPdfDocument>
    {
        public void Configure(EntityTypeBuilder<SubsidiaryScannedPdfDocument> b)
        {
            b.ToTable("scanned_pdf_documents", "subsidiary");
            b.HasKey(x => x.ScannedPdfDocumentId);
            b.Property(x => x.ScannedPdfDocumentId).HasColumnName("scanned_pdf_document_id");
            b.Property(x => x.SubsidiaryDocumentFileId).HasColumnName("subsidiary_document_file_id");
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
            b.HasOne(x => x.DocumentFile).WithOne(f => f.ScannedDocument).HasForeignKey<SubsidiaryScannedPdfDocument>(x => x.SubsidiaryDocumentFileId);
            b.HasOne(x => x.ExtractionStatus).WithMany().HasForeignKey(x => x.ExtractionStatusId);
        }
    }

    public class SubsidiaryScannedPdfPageConfiguration : IEntityTypeConfiguration<SubsidiaryScannedPdfPage>
    {
        public void Configure(EntityTypeBuilder<SubsidiaryScannedPdfPage> b)
        {
            b.ToTable("scanned_pdf_pages", "subsidiary");
            b.HasKey(x => x.ScannedPdfPageId);
            b.Property(x => x.ScannedPdfPageId).HasColumnName("scanned_pdf_page_id");
            b.Property(x => x.ScannedPdfDocumentId).HasColumnName("scanned_pdf_document_id");
            b.Property(x => x.PhysicalPageNumber).HasColumnName("physical_page_number");
            b.Property(x => x.ImageStorageKey).HasColumnName("image_storage_key");
            b.Property(x => x.OcrText).HasColumnName("ocr_text");
            b.Property(x => x.OcrConfidence).HasColumnName("ocr_confidence");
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
