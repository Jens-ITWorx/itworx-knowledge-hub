using ItWorx.KnowledgeHub.Domain.Migration;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ItWorx.KnowledgeHub.Infrastructure.Persistence.Configurations;

public sealed class ImportItemConfiguration : IEntityTypeConfiguration<ImportItem>
{
    public void Configure(EntityTypeBuilder<ImportItem> builder)
    {
        builder.ToTable("import_items");
        builder.HasKey(item => item.Id);

        builder.Property(item => item.SourceIdentity).HasColumnName("source_identity").HasMaxLength(2000).IsRequired();
        builder.Property(item => item.SourceKind).HasConversion<short>().IsRequired();
        builder.Property(item => item.SourceSha256).HasMaxLength(64).IsRequired();
        builder.Property(item => item.Status).HasConversion<short>().IsRequired();
        builder.Property(item => item.Diagnostic).HasMaxLength(2000);

        builder.HasIndex(item => new { item.ImportJobId, item.SourceIdentity }).IsUnique();
    }
}
