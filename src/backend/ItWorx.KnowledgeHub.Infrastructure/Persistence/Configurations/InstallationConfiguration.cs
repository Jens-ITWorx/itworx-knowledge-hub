using ItWorx.KnowledgeHub.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ItWorx.KnowledgeHub.Infrastructure.Persistence.Configurations;

public sealed class InstallationConfiguration : IEntityTypeConfiguration<Installation>
{
    public void Configure(EntityTypeBuilder<Installation> builder)
    {
        builder.ToTable("installations");
        builder.HasKey(installation => installation.Id);

        builder.Property(installation => installation.InstanceId).IsRequired();
        builder.Property(installation => installation.ProductVersion).HasMaxLength(50).IsRequired();
        builder.Property(installation => installation.SchemaVersion).HasMaxLength(50).IsRequired();
        builder.Property(installation => installation.PrimaryLocale).HasMaxLength(20).IsRequired();
        builder.Property(installation => installation.TimeZone).HasMaxLength(100).IsRequired();

        // The single row is created lazily by InstallationRepository on first access
        // (rather than via migration seed data) so ProductVersion/SchemaVersion reflect
        // the actually running build instead of a value frozen at migration-authoring
        // time. The fixed Installation.SingletonId primary key still guarantees at most
        // one row can ever exist.
    }
}
