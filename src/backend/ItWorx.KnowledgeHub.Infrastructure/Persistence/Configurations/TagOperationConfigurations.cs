using ItWorx.KnowledgeHub.Domain.Identity;
using ItWorx.KnowledgeHub.Domain.Knowledge;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ItWorx.KnowledgeHub.Infrastructure.Persistence.Configurations;

/// <summary>Workspace-wide label operations and their per-page before/after labels
/// (M12, ADR-044).</summary>
public sealed class TagOperationConfiguration : IEntityTypeConfiguration<TagOperation>
{
    public void Configure(EntityTypeBuilder<TagOperation> builder)
    {
        builder.ToTable("tag_operations");
        builder.HasKey(operation => operation.Id);
        builder.Property(operation => operation.Id).ValueGeneratedNever();
        builder.Property(operation => operation.Kind).HasConversion<short>().IsRequired();
        builder.Property(operation => operation.SourceTagsValue).HasColumnName("source_tags").IsRequired();
        builder.Ignore(operation => operation.SourceTags);
        builder.Ignore(operation => operation.IsUndone);
        builder.Property(operation => operation.TargetTag).HasMaxLength(Page.MaxTagLength);
        builder.Property(operation => operation.AffectedPageCount).IsRequired();
        builder.Property(operation => operation.CreatedAt).IsRequired();

        builder.HasMany(operation => operation.Items)
            .WithOne()
            .HasForeignKey(item => item.OperationId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(operation => operation.Items).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasOne<Workspace>().WithMany().HasForeignKey(operation => operation.WorkspaceId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(operation => operation.CreatedBy)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(operation => operation.UndoneBy)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(operation => new { operation.WorkspaceId, operation.CreatedAt });
    }
}

public sealed class TagOperationItemConfiguration : IEntityTypeConfiguration<TagOperationItem>
{
    public void Configure(EntityTypeBuilder<TagOperationItem> builder)
    {
        builder.ToTable("tag_operation_items");
        builder.HasKey(item => new { item.OperationId, item.PageId });
        builder.Property(item => item.TagsBeforeValue).HasColumnName("tags_before").IsRequired();
        builder.Property(item => item.TagsAfterValue).HasColumnName("tags_after").IsRequired();

        // A page purged from the trash can no longer be restored; its history row goes
        // with it instead of blocking the administrative purge.
        builder.HasOne<Page>().WithMany().HasForeignKey(item => item.PageId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(item => item.PageId);
    }
}
