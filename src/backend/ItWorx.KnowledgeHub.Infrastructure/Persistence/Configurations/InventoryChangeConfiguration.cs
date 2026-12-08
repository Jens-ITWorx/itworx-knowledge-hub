using ItWorx.KnowledgeHub.Domain.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ItWorx.KnowledgeHub.Infrastructure.Persistence.Configurations;

public sealed class InventoryChangeConfiguration : IEntityTypeConfiguration<InventoryChange>
{
    public void Configure(EntityTypeBuilder<InventoryChange> builder)
    {
        builder.ToTable("inventory_changes");
        builder.HasKey(change => change.Id);
        builder.Property(change => change.TargetKind).HasConversion<short>().IsRequired();
        builder.Property(change => change.SourceKey).HasMaxLength(500).IsRequired();
        builder.Property(change => change.ChangeKind).HasConversion<short>().IsRequired();
        builder.Property(change => change.ChangedFieldsValue).HasColumnName("changed_fields").HasColumnType("text[]").IsRequired();
        builder.Ignore(change => change.ChangedFields);
        builder.Property(change => change.RecordedAt).IsRequired();
        builder.HasIndex(change => new { change.WorkspaceId, change.SnapshotId });
        builder.HasIndex(change => new { change.TargetKind, change.TargetId });
    }
}
