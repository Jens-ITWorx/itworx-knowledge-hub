using ItWorx.KnowledgeHub.Domain.Knowledge;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ItWorx.KnowledgeHub.Infrastructure.Persistence.Configurations;

public sealed class DraftConfiguration : IEntityTypeConfiguration<Draft>
{
    public void Configure(EntityTypeBuilder<Draft> builder)
    {
        builder.ToTable("drafts");
        builder.HasKey(draft => draft.Id);

        builder.Property(draft => draft.DraftKey).HasMaxLength(200).IsRequired();
        builder.Property(draft => draft.Title).HasMaxLength(PageTitle.MaximumLength).IsRequired();
        builder.Property(draft => draft.Markdown).IsRequired();
        // Additive V2-R1 columns (docs/adr/ADR-025-v2-r1-data-integrity-remediation.md,
        // audit finding M3) — all nullable/optional so every pre-existing draft row
        // remains valid without a backfill.
        builder.Property(draft => draft.TagsValue).HasColumnName("tags").HasColumnType("text[]").IsRequired();
        builder.Ignore(draft => draft.Tags);
        builder.Property(draft => draft.DocumentType).HasMaxLength(50);
        builder.Property(draft => draft.DocumentStatus).HasMaxLength(50);
        builder.Property(draft => draft.ChangeSummary).HasMaxLength(1000);
        builder.Property(draft => draft.UpdatedAt).IsRequired();
        builder.Property(draft => draft.ExpiresAt).IsRequired();

        builder.HasIndex(draft => new { draft.WorkspaceId, draft.UserId, draft.DraftKey }).IsUnique();
        builder.HasIndex(draft => draft.ExpiresAt);
    }
}
