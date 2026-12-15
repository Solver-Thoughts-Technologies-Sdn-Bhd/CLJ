using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using XMLAutoTagger.Domain.Entities;

namespace XMLAutoTagger.Infrastructure.Persistence.Configurations
{
    public class MenuGroupConfiguration : IEntityTypeConfiguration<MenuGroup>
    {
        public void Configure(EntityTypeBuilder<MenuGroup> b)
        {
            b.ToTable("menu_groups", "user_mgmt");
            b.HasKey(x => x.MenuGroupId);
            b.Property(x => x.MenuGroupId).HasColumnName("menu_group_id");
            b.Property(x => x.GroupCode).HasColumnName("group_code").HasMaxLength(80).IsRequired();
            b.Property(x => x.GroupName).HasColumnName("group_name").HasMaxLength(120).IsRequired();
            b.Property(x => x.GroupOrder).HasColumnName("group_order");
            b.Property(x => x.IsActive).HasColumnName("is_active");
            b.Property(x => x.CreatedAt).HasColumnName("created_at");
            b.Property(x => x.UpdatedAt).HasColumnName("updated_at");
            b.Property(x => x.CreatedBy).HasColumnName("created_by");
            b.Property(x => x.UpdatedBy).HasColumnName("updated_by");
        }
    }
}
