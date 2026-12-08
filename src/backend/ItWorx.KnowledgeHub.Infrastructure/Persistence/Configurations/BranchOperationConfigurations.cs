using ItWorx.KnowledgeHub.Domain.Identity;
using ItWorx.KnowledgeHub.Domain.Knowledge;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ItWorx.KnowledgeHub.Infrastructure.Persistence.Configurations;

/// <summary>Operations on a page and its descendants, with each page's state before and
/// after (ADR-047).</summary>
public sealed class BranchOperationConfiguration : IEntityTypeConfiguration<BranchOperation>
{
    public void Configure(EntityTypeBuilder<BranchOperation> builder)
    {
        builder.ToTable("branch_operations");
        builder.HasKey(operation => operation.Id);
        builder.Property(operation => operation.Id).ValueGeneratedNever();
        builder.Property(operation => operation.Kind).HasConversion<short>().IsRequired();
        builder.Property(operation => operation.TargetStatus).HasConversion<short?>();
        builder.Property(operation => operation.RootTitle).HasMaxLength(PageTitle.MaximumLength).IsRequired();
        builder.Property(operation => operation.LabelsValue).HasColumnName("labels").IsRequired();
        builder.Ignore(operation => operation.Labels);
        builder.Ignore(operation => operation.IsUndone);
        builder.Property(operation => operation.AffectedPageCount).IsRequired();
        builder.Property(operation => operation.SkippedPageCount).IsRequired();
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

        // The root may later be purged from the trash; the history stays readable through
        // RootTitle, so the reference is not a foreign key.
        builder.HasIndex(operation => new { operation.WorkspaceId, operation.CreatedAt });
    }
}

public sealed class BranchOperationItemConfiguration : IEntityTypeConfiguration<BranchOperationItem>
{
    public void Configure(EntityTypeBuilder<BranchOperationItem> builder)
    {
        builder.ToTable("branch_operation_items");
        builder.HasKey(item => new { item.OperationId, item.PageId });
        builder.Property(item => item.StatusBefore).HasConversion<short>().IsRequired();
        builder.Property(item => item.StatusAfter).HasConversion<short?>();
        builder.Property(item => item.TagsBeforeValue).HasColumnName("tags_before").IsRequired();
        builder.Property(item => item.TagsAfterValue).HasColumnName("tags_after").IsRequired();

        // A page purged from the trash can no longer be restored; its history row goes
        // with it instead of blocking the administrative purge.
        builder.HasOne<Page>().WithMany().HasForeignKey(item => item.PageId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(item => item.PageId);
    }
}
