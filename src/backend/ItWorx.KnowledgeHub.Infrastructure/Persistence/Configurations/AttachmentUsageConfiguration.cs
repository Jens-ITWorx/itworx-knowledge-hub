using ItWorx.KnowledgeHub.Domain.Attachments;
using ItWorx.KnowledgeHub.Domain.Ingestion;
using ItWorx.KnowledgeHub.Domain.Knowledge;
using ItWorx.KnowledgeHub.Domain.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ItWorx.KnowledgeHub.Infrastructure.Persistence.Configurations;

public sealed class AttachmentUsageConfiguration : IEntityTypeConfiguration<AttachmentUsage>
{
    public void Configure(EntityTypeBuilder<AttachmentUsage> builder)
    {
        builder.ToTable("attachment_usages", table => table.HasCheckConstraint(
            "ck_attachment_usages_exactly_one_owner",
            // Staging-session, proposal and project owners extend page ownership exactly as
            // ADR-013 anticipated: nullable FKs plus a widened constraint, never a
            // polymorphic owner string. The sum form requires *exactly* one owner.
            "((page_id IS NOT NULL)::integer + (staging_session_id IS NOT NULL)::integer + (ingestion_proposal_id IS NOT NULL)::integer + (project_id IS NOT NULL)::integer) = 1"));

        builder.HasKey(usage => usage.Id);

        builder.Property(usage => usage.CreatedAt).IsRequired();

        builder.HasOne<AttachmentReference>()
            .WithMany()
            .HasForeignKey(usage => usage.AttachmentReferenceId)
            .OnDelete(DeleteBehavior.Cascade);

        // Restrict, not Cascade: a PageCreationSession row is never hard-deleted by any
        // code path (it only transitions Open -> Committed/Discarded, matching the
        // never-deleted ImportJob precedent) — Restrict makes that assumption an
        // enforced fact instead of a silent, untested cascade.
        builder.HasOne<PageCreationSession>()
            .WithMany()
            .HasForeignKey(usage => usage.StagingSessionId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<IngestionProposal>()
            .WithMany()
            .HasForeignKey(usage => usage.IngestionProposalId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Project>()
            .WithMany()
            .HasForeignKey(usage => usage.ProjectId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(usage => usage.AttachmentReferenceId);
        builder.HasIndex(usage => usage.PageId);
        builder.HasIndex(usage => usage.StagingSessionId);
        builder.HasIndex(usage => usage.IngestionProposalId);
        builder.HasIndex(usage => usage.ProjectId);
    }
}
