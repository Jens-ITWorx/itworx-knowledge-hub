using ItWorx.KnowledgeHub.Domain.Automation;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ItWorx.KnowledgeHub.Infrastructure.Persistence.Configurations;

public sealed class IdempotencyRecordConfiguration : IEntityTypeConfiguration<IdempotencyRecord>
{
    public void Configure(EntityTypeBuilder<IdempotencyRecord> builder)
    {
        builder.ToTable("idempotency_records");
        builder.HasKey(record => record.Id);

        builder.Property(record => record.CallerId).HasColumnName("caller_id").IsRequired();
        builder.Property(record => record.Key).HasColumnName("key").HasMaxLength(200).IsRequired();
        builder.Property(record => record.RequestFingerprint).HasColumnName("request_fingerprint").HasMaxLength(64).IsRequired();
        builder.Property(record => record.ResponseStatusCode).HasColumnName("response_status_code").IsRequired();
        builder.Property(record => record.ResponseBodyJson).HasColumnName("response_body_json").HasColumnType("text").IsRequired();
        builder.Property(record => record.CreatedAt).HasColumnName("created_at").IsRequired();
        builder.Property(record => record.ExpiresAt).HasColumnName("expires_at").IsRequired();

        builder.HasIndex(record => new { record.CallerId, record.Key }).IsUnique();
    }
}
