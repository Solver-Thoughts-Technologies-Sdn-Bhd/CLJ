using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using XMLAutoTagger.Domain.Entities.StateLegislation;

namespace XMLAutoTagger.Infrastructure.Persistence.Configurations;

public class StateDocumentFileConfiguration : IEntityTypeConfiguration<StateDocumentFile>
{
    public void Configure(EntityTypeBuilder<StateDocumentFile> b)
    {
        b.ToTable("document_files", "state");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).HasColumnName("id");
        b.Property(x => x.FileName).HasColumnName("file_name").IsRequired();
        b.Property(x => x.Pdf).HasColumnName("pdf").IsRequired();
        b.Property(x => x.UploadedBy).HasColumnName("uploaded_by");
        b.Property(x => x.UploadedAt).HasColumnName("uploaded_at");
    }
}

public class StateLegislationRecordConfiguration : IEntityTypeConfiguration<StateLegislationRecord>
{
    public void Configure(EntityTypeBuilder<StateLegislationRecord> b)
    {
        b.ToTable("legislation", "state");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).HasColumnName("id");
        b.Property(x => x.FileId).HasColumnName("file_id");
        b.Property(x => x.StateCode).HasColumnName("state_code").IsRequired();
        b.Property(x => x.Kind).HasColumnName("kind").IsRequired();
        b.Property(x => x.Language).HasColumnName("language").IsRequired();
        b.Property(x => x.DocumentYear).HasColumnName("document_year");
        b.Property(x => x.Number).HasColumnName("number").IsRequired();
        b.Property(x => x.Title).HasColumnName("title").IsRequired();
        b.Property(x => x.XmlName).HasColumnName("xml_name").IsRequired();
        b.Property(x => x.XmlContent).HasColumnName("xml_content").IsRequired();
        b.Property(x => x.Warnings).HasColumnName("warnings").IsRequired();
        b.Property(x => x.Status).HasColumnName("status").IsRequired();
        b.Property(x => x.CreatedAt).HasColumnName("created_at");
        b.Property(x => x.DeletedAt).HasColumnName("deleted_at");
        b.Property(x => x.Revision).HasColumnName("revision");
        b.HasOne(x => x.File).WithMany().HasForeignKey(x => x.FileId);
    }
}

public class StatePreambleConfiguration : IEntityTypeConfiguration<StatePreamble>
{
    public void Configure(EntityTypeBuilder<StatePreamble> b)
    {
        b.ToTable("preamble", "state");
        b.HasKey(x => x.LegislationId);
        b.Property(x => x.LegislationId).HasColumnName("legislation_id");
        b.Property(x => x.Content).HasColumnName("content").IsRequired();
    }
}

public class StateAmendmentConfiguration : IEntityTypeConfiguration<StateAmendment>
{
    public void Configure(EntityTypeBuilder<StateAmendment> b)
    {
        b.ToTable("amendment", "state");
        b.HasKey(x => x.LegislationId);
        b.Property(x => x.LegislationId).HasColumnName("legislation_id");
        b.Property(x => x.PrincipalNumber).HasColumnName("principal_number");
        b.Property(x => x.PrincipalTitle).HasColumnName("principal_title");
        b.Property(x => x.PrincipalReference).HasColumnName("principal_reference");
    }
}

public class StateSubsidiaryConfiguration : IEntityTypeConfiguration<StateSubsidiary>
{
    public void Configure(EntityTypeBuilder<StateSubsidiary> b)
    {
        b.ToTable("subsidiary", "state");
        b.HasKey(x => x.LegislationId);
        b.Property(x => x.LegislationId).HasColumnName("legislation_id");
        b.Property(x => x.ParentReference).HasColumnName("parent_reference");
    }
}

public class StateSectionConfiguration : IEntityTypeConfiguration<StateSection>
{
    public void Configure(EntityTypeBuilder<StateSection> b)
    {
        b.ToTable("sections", "state");
        b.HasKey(x => new { x.LegislationId, x.Ordinal });
        b.Property(x => x.LegislationId).HasColumnName("legislation_id");
        b.Property(x => x.Ordinal).HasColumnName("ordinal");
        b.Property(x => x.Number).HasColumnName("number");
        b.Property(x => x.Title).HasColumnName("title");
        b.Property(x => x.Content).HasColumnName("content").IsRequired();
    }
}

public class StateParagraphConfiguration : IEntityTypeConfiguration<StateParagraph>
{
    public void Configure(EntityTypeBuilder<StateParagraph> b)
    {
        b.ToTable("paragraphs", "state");
        b.HasKey(x => new { x.LegislationId, x.SectionOrdinal, x.Ordinal });
        b.Property(x => x.LegislationId).HasColumnName("legislation_id");
        b.Property(x => x.SectionOrdinal).HasColumnName("section_ordinal");
        b.Property(x => x.Ordinal).HasColumnName("ordinal");
        b.Property(x => x.Content).HasColumnName("content").IsRequired();
    }
}

public class StateScheduleConfiguration : IEntityTypeConfiguration<StateSchedule>
{
    public void Configure(EntityTypeBuilder<StateSchedule> b)
    {
        b.ToTable("schedules", "state");
        b.HasKey(x => new { x.LegislationId, x.Ordinal });
        b.Property(x => x.LegislationId).HasColumnName("legislation_id");
        b.Property(x => x.Ordinal).HasColumnName("ordinal");
        b.Property(x => x.Content).HasColumnName("content").IsRequired();
    }
}

public class StateScheduleTableConfiguration : IEntityTypeConfiguration<StateScheduleTable>
{
    public void Configure(EntityTypeBuilder<StateScheduleTable> b)
    {
        b.ToTable("schedule_tables", "state");
        b.HasKey(x => new { x.LegislationId, x.ScheduleOrdinal, x.Ordinal });
        b.Property(x => x.LegislationId).HasColumnName("legislation_id");
        b.Property(x => x.ScheduleOrdinal).HasColumnName("schedule_ordinal");
        b.Property(x => x.Ordinal).HasColumnName("ordinal");
        b.Property(x => x.Content).HasColumnName("content").IsRequired();
    }
}

public class StateReviewHistoryConfiguration : IEntityTypeConfiguration<StateReviewHistory>
{
    public void Configure(EntityTypeBuilder<StateReviewHistory> b)
    {
        b.ToTable("review_history", "state");
        b.HasKey(x => new { x.LegislationId, x.Revision });
        b.Property(x => x.LegislationId).HasColumnName("legislation_id");
        b.Property(x => x.Revision).HasColumnName("revision");
        b.Property(x => x.ActorId).HasColumnName("actor_id");
        b.Property(x => x.Action).HasColumnName("action").IsRequired();
        b.Property(x => x.Note).HasColumnName("note").IsRequired();
        b.Property(x => x.PreviousTitle).HasColumnName("previous_title").IsRequired();
        b.Property(x => x.NewTitle).HasColumnName("new_title").IsRequired();
        b.Property(x => x.ReviewedAt).HasColumnName("reviewed_at");
    }
}
