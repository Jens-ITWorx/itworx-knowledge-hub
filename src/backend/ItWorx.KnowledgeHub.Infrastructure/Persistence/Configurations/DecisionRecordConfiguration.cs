using ItWorx.KnowledgeHub.Domain.Decisions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ItWorx.KnowledgeHub.Infrastructure.Persistence.Configurations;

public sealed class DecisionRecordConfiguration : IEntityTypeConfiguration<DecisionRecord>
{
    public void Configure(EntityTypeBuilder<DecisionRecord> builder)
    {
        builder.ToTable("decision_records");
        builder.HasKey(decision => decision.Id);

        builder.Property(decision => decision.ProjectId).HasColumnName("project_id");
        builder.Property(decision => decision.PageId).HasColumnName("page_id").IsRequired();
        builder.Property(decision => decision.DecisionNumber).HasColumnName("decision_number").IsRequired();
        builder.Property(decision => decision.Status).HasColumnName("status").HasConversion<short>().IsRequired();
        builder.Property(decision => decision.DecisionDate).HasColumnName("decision_date").IsRequired();
        builder.Property(decision => decision.SupersedesDecisionId).HasColumnName("supersedes_decision_id");
        builder.Property(decision => decision.SupersededByDecisionId).HasColumnName("superseded_by_decision_id");
        builder.Property(decision => decision.Summary).HasColumnName("summary").HasMaxLength(2000).IsRequired();
        builder.Property(decision => decision.CreatedBy).HasColumnName("created_by").IsRequired();
        builder.Property(decision => decision.CreatedAt).HasColumnName("created_at").IsRequired();
        builder.Property(decision => decision.UpdatedAt).HasColumnName("updated_at").IsRequired();

        builder.Property<uint>("xmin").HasColumnName("xmin").HasColumnType("xid").ValueGeneratedOnAddOrUpdate().IsConcurrencyToken();

        builder.HasIndex(decision => decision.PageId).IsUnique();
        // "Unique accepted decision number per project" (docs/08-database-schema.md) —
        // partial unique indexes scoped to Accepted status only, split by whether the
        // decision belongs to a project or is workspace-level (ADR-014). The literal
        // `status = 1` is DecisionStatus.Accepted's stored HasConversion<short> value —
        // stable because this is an append-only enum (see ProblemTypes.cs's own
        // "never repurpose" convention).
        builder.HasIndex(decision => new { decision.ProjectId, decision.DecisionNumber })
            .HasDatabaseName("ix_decision_records_accepted_number_per_project")
            .IsUnique()
            .HasFilter("status = 1 AND project_id IS NOT NULL");
        builder.HasIndex(decision => new { decision.WorkspaceId, decision.DecisionNumber })
            .HasDatabaseName("ix_decision_records_accepted_number_workspace_level")
            .IsUnique()
            .HasFilter("status = 1 AND project_id IS NULL");
        builder.HasIndex(decision => new { decision.WorkspaceId, decision.Status });
        builder.HasIndex(decision => decision.ProjectId);
    }
}
