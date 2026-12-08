using ItWorx.KnowledgeHub.Domain.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ItWorx.KnowledgeHub.Infrastructure.Persistence.Configurations;

public sealed class InventorySnapshotConfiguration : IEntityTypeConfiguration<InventorySnapshot>
{
    public void Configure(EntityTypeBuilder<InventorySnapshot> builder)
    {
        builder.ToTable("inventory_snapshots");
        builder.HasKey(snapshot => snapshot.Id);
        builder.Property(snapshot => snapshot.SourceKey).HasMaxLength(200).IsRequired();
        builder.Property(snapshot => snapshot.SourceHash).HasMaxLength(128).IsRequired();
        builder.Property(snapshot => snapshot.CapturedAt).IsRequired();
        builder.Property(snapshot => snapshot.ImportedAt).IsRequired();
        builder.Property(snapshot => snapshot.HostCount).IsRequired();
        builder.Property(snapshot => snapshot.ServiceCount).IsRequired();
        builder.HasIndex(snapshot => new { snapshot.WorkspaceId, snapshot.SourceHash }).IsUnique();
        builder.HasIndex(snapshot => new { snapshot.WorkspaceId, snapshot.CapturedAt });
    }
}
