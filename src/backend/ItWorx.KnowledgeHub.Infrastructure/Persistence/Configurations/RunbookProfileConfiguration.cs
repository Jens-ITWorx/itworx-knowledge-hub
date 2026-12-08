using ItWorx.KnowledgeHub.Domain.Runbooks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ItWorx.KnowledgeHub.Infrastructure.Persistence.Configurations;

public sealed class RunbookProfileConfiguration : IEntityTypeConfiguration<RunbookProfile>
{
    public void Configure(EntityTypeBuilder<RunbookProfile> builder)
    {
        builder.ToTable("runbook_profiles");
        builder.HasKey(runbook => runbook.Id);

        builder.Property(runbook => runbook.PageId).HasColumnName("page_id").IsRequired();
        builder.Property(runbook => runbook.Owner).HasColumnName("owner").IsRequired();
        builder.Property(runbook => runbook.RiskLevel).HasColumnName("risk_level").HasConversion<short>().IsRequired();
        builder.Property(runbook => runbook.Status).HasColumnName("status").HasConversion<short>().IsRequired();
        builder.Property(runbook => runbook.RequiresMaintenanceWindow).HasColumnName("requires_maintenance_window").IsRequired();
        builder.Property(runbook => runbook.EstimatedDurationMinutes).HasColumnName("estimated_duration_minutes");
        builder.Property(runbook => runbook.ReviewDueAt).HasColumnName("review_due_at");
        builder.Property(runbook => runbook.LastValidatedAt).HasColumnName("last_validated_at");
        builder.Property(runbook => runbook.ValidatedBy).HasColumnName("validated_by");
        builder.Property(runbook => runbook.ValidatedAtRevisionNumber).HasColumnName("validated_at_revision_number");
        builder.Property(runbook => runbook.CreatedAt).HasColumnName("created_at").IsRequired();
        builder.Property(runbook => runbook.UpdatedAt).HasColumnName("updated_at").IsRequired();

        builder.Property<uint>("xmin").HasColumnName("xmin").HasColumnType("xid").ValueGeneratedOnAddOrUpdate().IsConcurrencyToken();

        builder.HasIndex(runbook => runbook.PageId).IsUnique();
        builder.HasIndex(runbook => new { runbook.RiskLevel, runbook.ReviewDueAt });
    }
}
