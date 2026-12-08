using ItWorx.KnowledgeHub.Domain.Migration;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ItWorx.KnowledgeHub.Infrastructure.Persistence.Configurations;

public sealed class ImportJobConfiguration : IEntityTypeConfiguration<ImportJob>
{
    public void Configure(EntityTypeBuilder<ImportJob> builder)
    {
        builder.ToTable("import_jobs");
        builder.HasKey(job => job.Id);

        builder.Property(job => job.AdapterName).HasMaxLength(200).IsRequired();
        builder.Property(job => job.SourceFingerprintSha256).HasColumnName("source_fingerprint_sha256").HasMaxLength(64).IsRequired();
        builder.Property(job => job.PlanHash).HasMaxLength(64);
        builder.Property(job => job.Status).HasConversion<short>().IsRequired();
        builder.Property(job => job.IdempotencyKey).HasMaxLength(200).IsRequired();
        builder.Property(job => job.CreatedAt).IsRequired();

        builder.HasIndex(job => new { job.WorkspaceId, job.IdempotencyKey }).IsUnique();
    }
}
