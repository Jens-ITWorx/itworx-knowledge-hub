using ItWorx.KnowledgeHub.Domain.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ItWorx.KnowledgeHub.Infrastructure.Persistence.Configurations;

public sealed class ProjectUpdateConfiguration : IEntityTypeConfiguration<ProjectUpdate>
{
    public void Configure(EntityTypeBuilder<ProjectUpdate> builder)
    {
        builder.ToTable("project_updates");
        builder.HasKey(update => update.Id);

        builder.Property(update => update.Category).HasColumnName("category").HasConversion<short>().IsRequired();
        builder.Property(update => update.Title).HasColumnName("title").HasMaxLength(ProjectUpdate.MaxTitleLength).IsRequired();
        builder.Property(update => update.SummaryMarkdown).HasColumnName("summary_markdown").IsRequired();
        builder.Property(update => update.VerificationStatus).HasColumnName("verification_status").HasConversion<short>().IsRequired();
        builder.Property(update => update.ActorId).HasColumnName("actor_id").IsRequired();
        builder.Property(update => update.OccurredAt).HasColumnName("occurred_at").IsRequired();
        builder.Property(update => update.CommitSha).HasColumnName("commit_sha").HasMaxLength(64);
        builder.Property(update => update.ReleaseTag).HasColumnName("release_tag").HasMaxLength(200);
        builder.Property(update => update.IssueIdentifier).HasColumnName("issue_identifier").HasMaxLength(200);
        builder.Property(update => update.Url).HasColumnName("url").HasMaxLength(2000);
        builder.Property(update => update.PageId).HasColumnName("page_id");
        builder.Property(update => update.DecisionRecordId).HasColumnName("decision_record_id");
        builder.Property(update => update.MilestoneId).HasColumnName("milestone_id");
        builder.Property(update => update.AttachmentReferenceId).HasColumnName("attachment_reference_id");
        builder.Property(update => update.SupersedesUpdateId).HasColumnName("supersedes_update_id");
        builder.Property(update => update.CreatedAt).HasColumnName("created_at").IsRequired();

        builder.HasIndex(update => new { update.ProjectId, update.OccurredAt, update.Id });
    }
}
