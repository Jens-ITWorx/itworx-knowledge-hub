using ItWorx.KnowledgeHub.Domain.Knowledge;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ItWorx.KnowledgeHub.Infrastructure.Persistence.Configurations;

public sealed class PageCreationSessionConfiguration : IEntityTypeConfiguration<PageCreationSession>
{
    public void Configure(EntityTypeBuilder<PageCreationSession> builder)
    {
        builder.ToTable("page_creation_sessions");
        builder.HasKey(session => session.Id);

        builder.Property(session => session.Status).HasConversion<short>().IsRequired();
        builder.Property(session => session.CreatedAt).IsRequired();
        builder.Property(session => session.ExpiresAt).IsRequired();

        // Optimistic concurrency: a session can only ever be committed once. Two
        // concurrent commit attempts (two tabs, a retry without a matching
        // Idempotency-Key) both load the row as Open, but only the first
        // SaveChangesAsync wins — the second's xmin has moved underneath it and EF
        // raises DbUpdateConcurrencyException, which the use case maps to a precise
        // "session is no longer open" problem response instead of a silent double
        // commit or an unhandled 500 (docs/adr/ADR-025-v2-r1-data-integrity-remediation.md).
        builder.Property<uint>("xmin").HasColumnName("xmin").HasColumnType("xid").ValueGeneratedOnAddOrUpdate().IsConcurrencyToken();

        builder.HasIndex(session => new { session.WorkspaceId, session.Status });
        builder.HasIndex(session => session.ExpiresAt);
    }
}
