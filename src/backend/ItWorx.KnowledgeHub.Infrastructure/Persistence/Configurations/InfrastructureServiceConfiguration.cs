using ItWorx.KnowledgeHub.Domain.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ItWorx.KnowledgeHub.Infrastructure.Persistence.Configurations;

public sealed class InfrastructureServiceConfiguration : IEntityTypeConfiguration<InfrastructureService>
{
    public void Configure(EntityTypeBuilder<InfrastructureService> builder)
    {
        builder.ToTable("infrastructure_services");
        builder.HasKey(service => service.Id);
        builder.Property(service => service.SourceKey).HasMaxLength(500).IsRequired();
        builder.Property(service => service.DetectedName).HasMaxLength(300).IsRequired();
        builder.Property(service => service.RuntimeKind).HasMaxLength(100).IsRequired();
        builder.Property(service => service.RuntimeStatus).HasMaxLength(100).IsRequired();
        builder.Property(service => service.Health).HasConversion<short>().IsRequired();
        builder.Property(service => service.ImageReference).HasMaxLength(2000).IsRequired();
        builder.Property(service => service.ImageDigest).HasMaxLength(500).IsRequired();
        builder.Property(service => service.RuntimeUser).HasMaxLength(200).IsRequired();
        builder.Property(service => service.Presence).HasConversion<short>().IsRequired();
        builder.Property(service => service.Confidence).HasConversion<short>().IsRequired();
        builder.Property(service => service.FirstSeenAt).IsRequired();
        builder.Property(service => service.LastSeenAt).IsRequired();
        builder.HasIndex(service => new { service.WorkspaceId, service.SourceKey }).IsUnique();
        builder.HasIndex(service => new { service.WorkspaceId, service.Presence, service.Health });
        builder.HasIndex(service => service.HostId);
        // Supports ListServiceSummariesAsync's cursor-paginated catalog query
        // (ORDER BY DetectedName, Id WHERE WorkspaceId = ...) — without this, Postgres
        // falls back to a full sequential scan plus a sort on every page (confirmed via
        // EXPLAIN ANALYZE in InfrastructureCatalogReleaseScaleTests.cs, V2-R4,
        // docs/adr/ADR-028-v2-r4-operations-and-release-integrity.md), which scales
        // linearly with total service count instead of with the requested page size.
        builder.HasIndex(service => new { service.WorkspaceId, service.DetectedName, service.Id });
    }
}
