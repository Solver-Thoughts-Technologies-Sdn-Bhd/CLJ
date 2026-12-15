using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using XMLAutoTagger.Domain.Entities.Legislation;

namespace XMLAutoTagger.Infrastructure.Persistence.Configurations.Legislation
{
    public class JurisdictionConfiguration : IEntityTypeConfiguration<Jurisdiction>
    {
        public void Configure(EntityTypeBuilder<Jurisdiction> b)
        {
            b.ToTable("jurisdictions", "legislation");
            b.HasKey(x => x.JurisdictionId);
            b.Property(x => x.JurisdictionId).HasColumnName("jurisdiction_id");
            b.Property(x => x.JurisdictionCode).HasColumnName("jurisdiction_code").IsRequired();
            b.Property(x => x.JurisdictionName).HasColumnName("jurisdiction_name").IsRequired();
            b.Property(x => x.DisplayOrder).HasColumnName("display_order");
            b.Property(x => x.Active).HasColumnName("active");
            b.Property(x => x.DeletedAt).HasColumnName("deleted_at");
            b.Property(x => x.CreatedAt).HasColumnName("created_at");
            b.Property(x => x.CreatedBy).HasColumnName("created_by");
            b.Property(x => x.UpdatedAt).HasColumnName("updated_at");
            b.Property(x => x.UpdatedBy).HasColumnName("updated_by");
        }
    }

    public class FileCategoryConfiguration : IEntityTypeConfiguration<FileCategory>
    {
        public void Configure(EntityTypeBuilder<FileCategory> b)
        {
            b.ToTable("file_categories", "legislation");
            b.HasKey(x => x.FileCategoryId);
            b.Property(x => x.FileCategoryId).HasColumnName("file_category_id");
            b.Property(x => x.JurisdictionId).HasColumnName("jurisdiction_id");
            b.Property(x => x.CategoryCode).HasColumnName("category_code").IsRequired();
            b.Property(x => x.CategoryNumber).HasColumnName("category_number");
            b.Property(x => x.CategoryName).HasColumnName("category_name").IsRequired();
            b.Property(x => x.UsesImplicitType).HasColumnName("uses_implicit_type");
            b.Property(x => x.Active).HasColumnName("active");
            b.Property(x => x.DeletedAt).HasColumnName("deleted_at");
            b.Property(x => x.CreatedAt).HasColumnName("created_at");
            b.Property(x => x.CreatedBy).HasColumnName("created_by");
            b.Property(x => x.UpdatedAt).HasColumnName("updated_at");
            b.Property(x => x.UpdatedBy).HasColumnName("updated_by");

            b.HasOne(x => x.Jurisdiction).WithMany(j => j.FileCategories).HasForeignKey(x => x.JurisdictionId);
        }
    }

    public class FileTypeConfiguration : IEntityTypeConfiguration<FileType>
    {
        public void Configure(EntityTypeBuilder<FileType> b)
        {
            b.ToTable("file_types", "legislation");
            b.HasKey(x => x.FileTypeId);
            b.Property(x => x.FileTypeId).HasColumnName("file_type_id");
            b.Property(x => x.FileCategoryId).HasColumnName("file_category_id");
            b.Property(x => x.TypeCode).HasColumnName("type_code").IsRequired();
            b.Property(x => x.TypeSuffix).HasColumnName("type_suffix");
            b.Property(x => x.TypeName).HasColumnName("type_name").IsRequired();
            b.Property(x => x.IsImplicit).HasColumnName("is_implicit");
            b.Property(x => x.Active).HasColumnName("active");
            b.Property(x => x.DeletedAt).HasColumnName("deleted_at");
            b.Property(x => x.CreatedAt).HasColumnName("created_at");
            b.Property(x => x.CreatedBy).HasColumnName("created_by");
            b.Property(x => x.UpdatedAt).HasColumnName("updated_at");
            b.Property(x => x.UpdatedBy).HasColumnName("updated_by");

            b.HasOne(x => x.FileCategory).WithMany(c => c.FileTypes).HasForeignKey(x => x.FileCategoryId);
        }
    }

    public class ExtractionStatusConfiguration : IEntityTypeConfiguration<ExtractionStatus>
    {
        public void Configure(EntityTypeBuilder<ExtractionStatus> b)
        {
            b.ToTable("extraction_statuses", "legislation");
            b.HasKey(x => x.ExtractionStatusId);
            b.Property(x => x.ExtractionStatusId).HasColumnName("extraction_status_id");
            b.Property(x => x.StatusCode).HasColumnName("status_code").IsRequired();
            b.Property(x => x.DisplayName).HasColumnName("display_name").IsRequired();
            b.Property(x => x.DisplayOrder).HasColumnName("display_order");
            b.Property(x => x.Active).HasColumnName("active");
            b.Property(x => x.DeletedAt).HasColumnName("deleted_at");
            b.Property(x => x.CreatedAt).HasColumnName("created_at");
            b.Property(x => x.CreatedBy).HasColumnName("created_by");
            b.Property(x => x.UpdatedAt).HasColumnName("updated_at");
            b.Property(x => x.UpdatedBy).HasColumnName("updated_by");
        }
    }

    public class ActSubjectConfiguration : IEntityTypeConfiguration<ActSubject>
    {
        public void Configure(EntityTypeBuilder<ActSubject> b)
        {
            b.ToTable("act_subjects", "legislation");
            b.HasKey(x => x.ActSubjectsId);
            b.Property(x => x.ActSubjectsId).HasColumnName("act_subjects_id");
            b.Property(x => x.ActSubjectsCode).HasColumnName("act_subjects_code").IsRequired();
            b.Property(x => x.ActSubjectsName).HasColumnName("act_subjects_name").IsRequired();
            b.Property(x => x.DisplayOrder).HasColumnName("display_order");
            b.Property(x => x.Active).HasColumnName("active");
            b.Property(x => x.DeletedAt).HasColumnName("deleted_at");
            b.Property(x => x.CreatedAt).HasColumnName("created_at");
            b.Property(x => x.CreatedBy).HasColumnName("created_by");
            b.Property(x => x.UpdatedAt).HasColumnName("updated_at");
            b.Property(x => x.UpdatedBy).HasColumnName("updated_by");
        }
    }

    public class LegislationRecordConfiguration : IEntityTypeConfiguration<LegislationRecord>
    {
        public void Configure(EntityTypeBuilder<LegislationRecord> b)
        {
            b.ToTable("legislation", "legislation");
            b.HasKey(x => x.LegislationId);
            b.Property(x => x.LegislationId).HasColumnName("legislation_id");
            b.Property(x => x.LegislationLevel).HasColumnName("legislation_level").IsRequired();
            b.Property(x => x.WebsiteList).HasColumnName("website_list");
            b.Property(x => x.LegislationType).HasColumnName("legislation_type");
            b.Property(x => x.LegislationSubject).HasColumnName("legislation_subject");
            b.Property(x => x.LegislationCategory).HasColumnName("legislation_category");
            b.Property(x => x.Country).HasColumnName("country");
            b.Property(x => x.Language).HasColumnName("language");
            b.Property(x => x.RoyalAssent).HasColumnName("royal_assent").HasColumnType("date");
            b.Property(x => x.TableInParliament).HasColumnName("table_in_parliament").HasColumnType("date");
            b.Property(x => x.Number).HasColumnName("number");
            b.Property(x => x.Title).HasColumnName("title");
            b.Property(x => x.StateApplied).HasColumnName("state_applied");
            b.Property(x => x.PrincipalActDfn).HasColumnName("principal_act_dfn");
            b.Property(x => x.PrincipalActNo).HasColumnName("principal_act_no");
            b.Property(x => x.PrincipalActTitle).HasColumnName("principal_act_title");
            b.Property(x => x.InForceFrom).HasColumnName("in_force_from").HasColumnType("date");
            b.Property(x => x.GazetteDate).HasColumnName("gazette_date").HasColumnType("date");
            b.Property(x => x.LegislationAmend).HasColumnName("legislation_amend");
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

    public class LegislationPreambleConfiguration : IEntityTypeConfiguration<LegislationPreamble>
    {
        public void Configure(EntityTypeBuilder<LegislationPreamble> b)
        {
            b.ToTable("legislation_preamble", "legislation");
            b.HasKey(x => x.LegislationPreambleId);
            b.Property(x => x.LegislationPreambleId).HasColumnName("legislation_preamble_id");
            b.Property(x => x.LegislationId).HasColumnName("legislation_id");
            b.Property(x => x.ParaOrder).HasColumnName("para_order");
            b.Property(x => x.Content).HasColumnName("content");
            b.Property(x => x.Active).HasColumnName("active");
            b.Property(x => x.DeletedAt).HasColumnName("deleted_at");
            b.Property(x => x.CreatedAt).HasColumnName("created_at");
            b.Property(x => x.CreatedBy).HasColumnName("created_by");
            b.Property(x => x.UpdatedAt).HasColumnName("updated_at");
            b.Property(x => x.UpdatedBy).HasColumnName("updated_by");

            b.HasOne(x => x.Legislation).WithMany(l => l.Preambles).HasForeignKey(x => x.LegislationId);
        }
    }

    public class LegislationPartConfiguration : IEntityTypeConfiguration<LegislationPart>
    {
        public void Configure(EntityTypeBuilder<LegislationPart> b)
        {
            b.ToTable("legislation_part", "legislation");
            b.HasKey(x => x.LegislationPartId);
            b.Property(x => x.LegislationPartId).HasColumnName("legislation_part_id");
            b.Property(x => x.LegislationId).HasColumnName("legislation_id");
            b.Property(x => x.ParentLegislationPartId).HasColumnName("parent_legislation_part_id");
            b.Property(x => x.PartType).HasColumnName("part_type").IsRequired();
            b.Property(x => x.PartLevel).HasColumnName("part_level");
            b.Property(x => x.PartOrder).HasColumnName("part_order");
            b.Property(x => x.PartNumber).HasColumnName("part_number");
            b.Property(x => x.PartTitle).HasColumnName("part_title");
            b.Property(x => x.Active).HasColumnName("active");
            b.Property(x => x.DeletedAt).HasColumnName("deleted_at");
            b.Property(x => x.CreatedAt).HasColumnName("created_at");
            b.Property(x => x.CreatedBy).HasColumnName("created_by");
            b.Property(x => x.UpdatedAt).HasColumnName("updated_at");
            b.Property(x => x.UpdatedBy).HasColumnName("updated_by");

            b.HasOne(x => x.Legislation).WithMany(l => l.Parts).HasForeignKey(x => x.LegislationId);
        }
    }

    public class LegislationSectionConfiguration : IEntityTypeConfiguration<LegislationSection>
    {
        public void Configure(EntityTypeBuilder<LegislationSection> b)
        {
            b.ToTable("legislation_section", "legislation");
            b.HasKey(x => x.LegislationSectionId);
            b.Property(x => x.LegislationSectionId).HasColumnName("legislation_section_id");
            b.Property(x => x.LegislationId).HasColumnName("legislation_id");
            b.Property(x => x.LegislationPartId).HasColumnName("legislation_part_id");
            b.Property(x => x.SectionOrder).HasColumnName("section_order");
            b.Property(x => x.SectionNo).HasColumnName("section_no");
            b.Property(x => x.SectionTitle).HasColumnName("section_title");
            b.Property(x => x.Active).HasColumnName("active");
            b.Property(x => x.DeletedAt).HasColumnName("deleted_at");
            b.Property(x => x.CreatedAt).HasColumnName("created_at");
            b.Property(x => x.CreatedBy).HasColumnName("created_by");
            b.Property(x => x.UpdatedAt).HasColumnName("updated_at");
            b.Property(x => x.UpdatedBy).HasColumnName("updated_by");

            b.HasOne(x => x.Legislation).WithMany(l => l.Sections).HasForeignKey(x => x.LegislationId);
            b.HasOne(x => x.Part).WithMany(p => p.Sections).HasForeignKey(x => x.LegislationPartId);
        }
    }

    public class LegislationSectionParaConfiguration : IEntityTypeConfiguration<LegislationSectionPara>
    {
        public void Configure(EntityTypeBuilder<LegislationSectionPara> b)
        {
            b.ToTable("legislation_section_para", "legislation");
            b.HasKey(x => x.SectionParaId);
            b.Property(x => x.SectionParaId).HasColumnName("section_para_id");
            b.Property(x => x.SectionId).HasColumnName("section_id");
            b.Property(x => x.ParaOrder).HasColumnName("para_order");
            b.Property(x => x.Content).HasColumnName("content");
            b.Property(x => x.Active).HasColumnName("active");
            b.Property(x => x.DeletedAt).HasColumnName("deleted_at");
            b.Property(x => x.CreatedAt).HasColumnName("created_at");
            b.Property(x => x.CreatedBy).HasColumnName("created_by");
            b.Property(x => x.UpdatedAt).HasColumnName("updated_at");
            b.Property(x => x.UpdatedBy).HasColumnName("updated_by");

            b.HasOne(x => x.Section).WithMany(s => s.Paragraphs).HasForeignKey(x => x.SectionId);
        }
    }

    public class LegislationDocumentFileConfiguration : IEntityTypeConfiguration<LegislationDocumentFile>
    {
        public void Configure(EntityTypeBuilder<LegislationDocumentFile> b)
        {
            b.ToTable("legislation_document_files", "legislation");
            b.HasKey(x => x.LegislationDocumentFileId);
            b.Property(x => x.LegislationDocumentFileId).HasColumnName("legislation_document_file_id");
            b.Property(x => x.LegislationId).HasColumnName("legislation_id");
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

            b.HasOne(x => x.Legislation).WithMany(l => l.DocumentFiles).HasForeignKey(x => x.LegislationId);
            b.HasOne(x => x.ExtractionStatus).WithMany().HasForeignKey(x => x.ExtractionStatusId);
        }
    }

    public class ScannedPdfDocumentConfiguration : IEntityTypeConfiguration<ScannedPdfDocument>
    {
        public void Configure(EntityTypeBuilder<ScannedPdfDocument> b)
        {
            b.ToTable("scanned_pdf_documents", "legislation");
            b.HasKey(x => x.ScannedPdfDocumentId);
            b.Property(x => x.ScannedPdfDocumentId).HasColumnName("scanned_pdf_document_id");
            b.Property(x => x.LegislationDocumentFileId).HasColumnName("legislation_document_file_id");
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

            b.HasOne(x => x.DocumentFile).WithOne(f => f.ScannedDocument).HasForeignKey<ScannedPdfDocument>(x => x.LegislationDocumentFileId);
            b.HasOne(x => x.ExtractionStatus).WithMany().HasForeignKey(x => x.ExtractionStatusId);
        }
    }

    public class ScannedPdfPageConfiguration : IEntityTypeConfiguration<ScannedPdfPage>
    {
        public void Configure(EntityTypeBuilder<ScannedPdfPage> b)
        {
            b.ToTable("scanned_pdf_pages", "legislation");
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
