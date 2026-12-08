using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ItWorx.KnowledgeHub.Infrastructure.Persistence.Configurations;

public sealed class AuditEventConfiguration : IEntityTypeConfiguration<AuditEventEntity>
{
    public void Configure(EntityTypeBuilder<AuditEventEntity> builder)
    {
        builder.ToTable("audit_events");
        builder.HasKey(auditEvent => auditEvent.Id);
        builder.Property(auditEvent => auditEvent.Id).ValueGeneratedOnAdd();

        builder.Property(auditEvent => auditEvent.ActorKind).HasMaxLength(30).IsRequired();
        builder.Property(auditEvent => auditEvent.Source).HasMaxLength(30).IsRequired();
        builder.Property(auditEvent => auditEvent.Action).HasMaxLength(100).IsRequired();
        builder.Property(auditEvent => auditEvent.TargetType).HasMaxLength(50);
        builder.Property(auditEvent => auditEvent.TargetId).HasMaxLength(100);
        builder.Property(auditEvent => auditEvent.Summary).HasMaxLength(500).IsRequired();
        builder.Property(auditEvent => auditEvent.CorrelationId).HasMaxLength(100);
        builder.Property(auditEvent => auditEvent.OccurredAt).IsRequired();

        builder.HasIndex(auditEvent => auditEvent.OccurredAt);
        builder.HasIndex(auditEvent => new { auditEvent.ActorId, auditEvent.OccurredAt });
        builder.HasIndex(auditEvent => auditEvent.CorrelationId);
    }
}
