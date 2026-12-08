using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TADSS.Infrastructure.Persistence.Entities;

namespace TADSS.Infrastructure.Persistence.Configurations;

/// <summary>
/// Cấu hình bảng <c>tadss.policy_sets</c> (Epic 6D, K7; append-only, unique theo băm nội dung).
/// </summary>
public class PolicySetConfiguration : IEntityTypeConfiguration<PolicySetEntity>
{
    public void Configure(EntityTypeBuilder<PolicySetEntity> builder)
    {
        builder.ToTable("policy_sets", "tadss");

        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id)
            .HasColumnName("id")
            .HasDefaultValueSql("gen_random_uuid()");

        builder.Property(e => e.SetVersion).HasColumnName("set_version").HasMaxLength(64).IsRequired();
        builder.Property(e => e.ContentSha256).HasColumnName("content_sha256").HasMaxLength(64).IsFixedLength().IsRequired();
        builder.Property(e => e.Content).HasColumnName("content").HasColumnType("jsonb").IsRequired();
        builder.Property(e => e.CreatedAt).HasColumnName("created_at").IsRequired();

        // Một nội dung chỉ một dòng: nhiều instance cùng nạp một bộ chính sách thì dùng chung id
        builder.HasIndex(e => e.ContentSha256, "uq_policy_sets_content_sha256")
            .HasDatabaseName("uq_policy_sets_content_sha256")
            .IsUnique();
    }
}
