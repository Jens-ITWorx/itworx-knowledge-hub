using ItWorx.KnowledgeHub.Domain.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ItWorx.KnowledgeHub.Infrastructure.Persistence.Configurations;

public sealed class InfrastructureHostConfiguration : IEntityTypeConfiguration<InfrastructureHost>
{
    public void Configure(EntityTypeBuilder<InfrastructureHost> builder)
    {
        builder.ToTable("infrastructure_hosts");
        builder.HasKey(host => host.Id);
        builder.Property(host => host.SourceKey).HasMaxLength(300).IsRequired();
        builder.Property(host => host.Hostname).HasMaxLength(300).IsRequired();
        builder.Property(host => host.OperatingSystem).HasMaxLength(500).IsRequired();
        builder.Property(host => host.KernelVersion).HasMaxLength(200).IsRequired();
        builder.Property(host => host.Architecture).HasMaxLength(100).IsRequired();
        builder.Property(host => host.Presence).HasConversion<short>().IsRequired();
        builder.Property(host => host.FirstSeenAt).IsRequired();
        builder.Property(host => host.LastSeenAt).IsRequired();
        builder.HasIndex(host => new { host.WorkspaceId, host.SourceKey }).IsUnique();
        builder.HasIndex(host => new { host.WorkspaceId, host.Presence });
    }
}
