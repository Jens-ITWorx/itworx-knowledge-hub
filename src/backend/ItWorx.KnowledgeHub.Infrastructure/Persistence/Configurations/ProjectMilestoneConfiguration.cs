using ItWorx.KnowledgeHub.Domain.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ItWorx.KnowledgeHub.Infrastructure.Persistence.Configurations;

public sealed class ProjectMilestoneConfiguration : IEntityTypeConfiguration<ProjectMilestone>
{
    public void Configure(EntityTypeBuilder<ProjectMilestone> builder)
    {
        builder.ToTable("project_milestones");
        builder.HasKey(milestone => milestone.Id);

        builder.Ignore(milestone => milestone.SortKey);

        builder.Property(milestone => milestone.Name).HasColumnName("name").HasMaxLength(200).IsRequired();
        builder.Property(milestone => milestone.SortKeyValue).HasColumnName("sort_key").HasMaxLength(12).IsRequired();
        builder.Property(milestone => milestone.State).HasColumnName("state").HasConversion<short>().IsRequired();
        builder.Property(milestone => milestone.TargetDate).HasColumnName("target_date");
        builder.Property(milestone => milestone.CompletionDate).HasColumnName("completion_date");
        builder.Property(milestone => milestone.Summary).HasColumnName("summary").IsRequired();
        builder.Property(milestone => milestone.SuccessCriteria).HasColumnName("success_criteria").IsRequired();
        builder.Property(milestone => milestone.CreatedAt).HasColumnName("created_at").IsRequired();
        builder.Property(milestone => milestone.UpdatedAt).HasColumnName("updated_at").IsRequired();

        builder.Property<uint>("xmin").HasColumnName("xmin").HasColumnType("xid").ValueGeneratedOnAddOrUpdate().IsConcurrencyToken();

        builder.HasIndex(milestone => new { milestone.ProjectId, milestone.SortKeyValue });
    }
}
