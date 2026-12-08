using ItWorx.KnowledgeHub.Domain.Ingestion;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ItWorx.KnowledgeHub.Infrastructure.Persistence.Configurations;

public sealed class IngestionProposalConfiguration : IEntityTypeConfiguration<IngestionProposal>
{
    public void Configure(EntityTypeBuilder<IngestionProposal> builder)
    {
        builder.ToTable("ingestion_proposals");
        builder.HasKey(proposal => proposal.Id);
        builder.Property(proposal => proposal.CorrelationId).HasMaxLength(200).IsRequired();
        builder.Property(proposal => proposal.IdempotencyKey).HasMaxLength(200).IsRequired();
        builder.Property(proposal => proposal.Manifest).IsRequired();
        builder.Property(proposal => proposal.Analysis);
        builder.Property(proposal => proposal.ReviewerComment).HasMaxLength(2000);
        builder.Property(proposal => proposal.Status).HasConversion<short>().IsRequired();
        builder.Property(proposal => proposal.FailedLifecycleStatus).HasConversion<short>();
        builder.Property(proposal => proposal.FailedProcessingStage).HasConversion<short>();
        builder.Property(proposal => proposal.FailureErrorType).HasMaxLength(64).IsUnicode(false);
        builder.Property(proposal => proposal.FailureMessage).HasMaxLength(256);
        builder.Property(proposal => proposal.PublishedPageId);
        builder.Property(proposal => proposal.PublishedPageRevisionNumber);
        builder.Property(proposal => proposal.PublicationIdempotencyKey).HasMaxLength(200);
        builder.OwnsOne(proposal => proposal.Publication, publication =>
        {
            publication.Property(item => item.MutationKind).HasColumnName("publication_mutation_kind").HasConversion<short>();
            publication.Property(item => item.Title).HasColumnName("publication_title").HasMaxLength(200);
            publication.Property(item => item.Markdown).HasColumnName("publication_markdown");
            publication.Property(item => item.DocumentType).HasColumnName("publication_document_type").HasMaxLength(64);
            publication.Property(item => item.DocumentStatus).HasColumnName("publication_document_status").HasMaxLength(64);
            publication.Property(item => item.ParentPageId).HasColumnName("publication_parent_page_id");
            publication.Property(item => item.TargetPageId).HasColumnName("publication_target_page_id");
            publication.Property(item => item.ExpectedTargetETag).HasColumnName("publication_expected_target_etag").HasMaxLength(32);
        });
        builder.HasIndex(proposal => new { proposal.WorkspaceId, proposal.IdempotencyKey }).IsUnique();
        builder.Property<uint>("xmin").HasColumnName("xmin").HasColumnType("xid").ValueGeneratedOnAddOrUpdate().IsConcurrencyToken();

        builder.HasMany(proposal => proposal.Revisions).WithOne().HasForeignKey("IngestionProposalId").IsRequired().OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(proposal => proposal.Revisions).HasField("revisions").UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasMany(proposal => proposal.Sources).WithOne().HasForeignKey("IngestionProposalId").IsRequired().OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(proposal => proposal.Sources).HasField("sources").UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

public sealed class IngestionProposalRevisionConfiguration : IEntityTypeConfiguration<IngestionProposalRevision>
{
    public void Configure(EntityTypeBuilder<IngestionProposalRevision> builder)
    {
        builder.ToTable("ingestion_proposal_revisions");
        builder.HasKey(revision => revision.Id);
        // The aggregate assigns UUIDs before adding children to an already-tracked
        // proposal. Mark these keys as client-generated-but-not-store-generated so
        // EF treats newly discovered collection members as Added, not as existing
        // rows that should be updated.
        builder.Property(revision => revision.Id).ValueGeneratedNever();
        builder.Property(revision => revision.Status).HasConversion<short>().IsRequired();
        builder.Property(revision => revision.Operation).HasMaxLength(64).IsUnicode(false).IsRequired();
        builder.Property(revision => revision.Manifest).IsRequired();
        builder.Property(revision => revision.ReviewerComment).HasMaxLength(2000);
        builder.Property(revision => revision.FailedLifecycleStatus).HasConversion<short>();
        builder.Property(revision => revision.FailedProcessingStage).HasConversion<short>();
        builder.Property(revision => revision.FailureErrorType).HasMaxLength(64).IsUnicode(false);
        builder.Property(revision => revision.FailureMessage).HasMaxLength(256);
        builder.HasIndex("IngestionProposalId", nameof(IngestionProposalRevision.RevisionNumber)).IsUnique();
    }
}

public sealed class IngestionProposalSourceConfiguration : IEntityTypeConfiguration<IngestionProposalSource>
{
    public void Configure(EntityTypeBuilder<IngestionProposalSource> builder)
    {
        builder.ToTable("ingestion_proposal_sources");
        builder.HasKey(source => source.Id);
        builder.Property(source => source.Id).ValueGeneratedNever();
        builder.Property(source => source.FileName).HasMaxLength(255).IsRequired();
        builder.Property(source => source.MimeType).HasMaxLength(127).IsUnicode(false).IsRequired();
        builder.Property(source => source.DigestSha256).HasMaxLength(64).IsUnicode(false).IsRequired();
        builder.Property(source => source.ScanResult).HasMaxLength(64).IsUnicode(false).IsRequired();
        builder.HasIndex("IngestionProposalId", nameof(IngestionProposalSource.DigestSha256));
    }
}
