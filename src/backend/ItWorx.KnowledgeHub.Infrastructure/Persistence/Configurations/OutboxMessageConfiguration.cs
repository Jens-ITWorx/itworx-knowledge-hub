using ItWorx.KnowledgeHub.Domain.Automation;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ItWorx.KnowledgeHub.Infrastructure.Persistence.Configurations;

public sealed class OutboxMessageConfiguration : IEntityTypeConfiguration<OutboxMessage>
{
    public void Configure(EntityTypeBuilder<OutboxMessage> builder)
    {
        builder.ToTable("outbox_messages");
        builder.HasKey(message => message.Id);

        builder.Ignore(message => message.IsProcessed);

        builder.Property(message => message.EventType).HasColumnName("event_type").HasMaxLength(100).IsRequired();
        builder.Property(message => message.AggregateType).HasColumnName("aggregate_type").HasMaxLength(50).IsRequired();
        builder.Property(message => message.AggregateId).HasColumnName("aggregate_id").HasMaxLength(64).IsRequired();
        builder.Property(message => message.PayloadJson).HasColumnName("payload_json").HasColumnType("text").IsRequired();
        builder.Property(message => message.CreatedAt).HasColumnName("created_at").IsRequired();
        builder.Property(message => message.AvailableAt).HasColumnName("available_at").IsRequired();
        builder.Property(message => message.ProcessedAt).HasColumnName("processed_at");
        builder.Property(message => message.Attempts).HasColumnName("attempts").IsRequired();
        builder.Property(message => message.LastError).HasColumnName("last_error").HasMaxLength(2000);

        // Index unprocessed (available_at, id) — the future dispatcher's poll query
        // (docs/08-database-schema.md "outbox_messages").
        builder.HasIndex(message => new { message.AvailableAt, message.Id })
            .HasDatabaseName("ix_outbox_messages_available_at_id")
            .HasFilter("processed_at IS NULL");
    }
}
