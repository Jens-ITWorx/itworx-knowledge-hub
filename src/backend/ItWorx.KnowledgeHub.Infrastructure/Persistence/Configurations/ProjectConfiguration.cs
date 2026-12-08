using ItWorx.KnowledgeHub.Domain.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ItWorx.KnowledgeHub.Infrastructure.Persistence.Configurations;

public sealed class ProjectConfiguration : IEntityTypeConfiguration<Project>
{
    public void Configure(EntityTypeBuilder<Project> builder)
    {
        builder.ToTable("projects");
        builder.HasKey(project => project.Id);

        builder.Property(project => project.Name).HasColumnName("name").HasMaxLength(200).IsRequired();
        builder.Property(project => project.Slug).HasColumnName("slug").HasMaxLength(320).IsRequired();
        builder.Property(project => project.Summary).HasColumnName("summary").HasMaxLength(2000).IsRequired();
        builder.Property(project => project.Status).HasColumnName("status").HasConversion<short>().IsRequired();
        builder.Property(project => project.Priority).HasColumnName("priority").HasConversion<short>().IsRequired();
        builder.Property(project => project.CurrentStateMarkdown).HasColumnName("current_state_markdown").IsRequired();
        builder.Property(project => project.OwnerId).HasColumnName("owner_id").IsRequired();
        builder.Property(project => project.StartDate).HasColumnName("start_date");
        builder.Property(project => project.TargetDate).HasColumnName("target_date");
        builder.Property(project => project.CompletionDate).HasColumnName("completion_date");
        builder.Property(project => project.RepositoryUrl).HasColumnName("repository_url").HasMaxLength(2000);
        builder.Property(project => project.LiveUrl).HasColumnName("live_url").HasMaxLength(2000);
        builder.Property(project => project.DocumentationUrl).HasColumnName("documentation_url").HasMaxLength(2000);
        builder.Property(project => project.IssueTrackerUrl).HasColumnName("issue_tracker_url").HasMaxLength(2000);
        builder.Property(project => project.IconAttachmentReferenceId).HasColumnName("icon_attachment_reference_id");
        builder.Property(project => project.TechnologiesValue).HasColumnName("technologies").HasColumnType("text[]").IsRequired();
        builder.Ignore(project => project.Technologies);
        builder.Property(project => project.CreatedBy).HasColumnName("created_by").IsRequired();
        builder.Property(project => project.CreatedAt).HasColumnName("created_at").IsRequired();
        builder.Property(project => project.UpdatedAt).HasColumnName("updated_at").IsRequired();
        builder.Ignore(project => project.IsArchived);

        builder.Property<uint>("xmin").HasColumnName("xmin").HasColumnType("xid").ValueGeneratedOnAddOrUpdate().IsConcurrencyToken();

        builder.HasIndex(project => new { project.WorkspaceId, project.Slug }).IsUnique();
        builder.HasIndex(project => new { project.WorkspaceId, project.Status });
        builder.HasIndex(project => project.IconAttachmentReferenceId).IsUnique();

        builder.HasOne<ItWorx.KnowledgeHub.Domain.Attachments.AttachmentReference>()
            .WithMany()
            .HasForeignKey(project => project.IconAttachmentReferenceId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
