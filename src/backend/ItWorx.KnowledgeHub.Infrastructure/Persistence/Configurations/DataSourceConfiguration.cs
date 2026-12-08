using ItWorx.KnowledgeHub.Domain.Identity;
using ItWorx.KnowledgeHub.Domain.Sources;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ItWorx.KnowledgeHub.Infrastructure.Persistence.Configurations;

public sealed class DataSourceConfiguration : IEntityTypeConfiguration<DataSource>
{
    public void Configure(EntityTypeBuilder<DataSource> builder)
    {
        builder.ToTable("data_sources");
        builder.HasKey(source => source.Id);
        builder.Property(source => source.Id).ValueGeneratedNever();
        builder.Property(source => source.SourceKey).HasMaxLength(200).IsRequired();
        builder.Property(source => source.DisplayName).HasMaxLength(120).IsRequired();
        builder.Property(source => source.Kind).HasConversion<string>().HasMaxLength(30);
        builder.Property(source => source.LastErrorCode).HasMaxLength(30);
        builder.Property(source => source.LastCorrelationId).HasMaxLength(100);
        builder.Property(source => source.Version).IsConcurrencyToken();
        builder.HasIndex(source => new { source.WorkspaceId, source.SourceKey }).IsUnique();
        builder.HasOne<Workspace>().WithMany().HasForeignKey(source => source.WorkspaceId).OnDelete(DeleteBehavior.Restrict);
    }
}
