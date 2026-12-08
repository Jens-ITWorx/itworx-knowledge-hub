using ItWorx.KnowledgeHub.Domain.Migration;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ItWorx.KnowledgeHub.Infrastructure.Persistence.Configurations;

public sealed class ImportProvenanceConfiguration : IEntityTypeConfiguration<ImportProvenance>
{
    public void Configure(EntityTypeBuilder<ImportProvenance> builder)
    {
        builder.ToTable("import_provenance");
        builder.HasKey(provenance => provenance.Id);

        builder.Property(provenance => provenance.TargetEntityType).HasConversion<short>().IsRequired();
        builder.Property(provenance => provenance.CreatedAt).IsRequired();

        builder.HasIndex(provenance => provenance.ImportJobId);
        builder.HasIndex(provenance => new { provenance.TargetEntityType, provenance.TargetEntityId });
    }
}
