using ItWorx.KnowledgeHub.Domain.Knowledge;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ItWorx.KnowledgeHub.Infrastructure.Persistence.Configurations;

public sealed class PageRevisionConfiguration : IEntityTypeConfiguration<PageRevision>
{
    public void Configure(EntityTypeBuilder<PageRevision> builder)
    {
        builder.ToTable("page_revisions");
        builder.HasKey(revision => revision.Id);

        builder.Property(revision => revision.Title).HasMaxLength(PageTitle.MaximumLength).IsRequired();
        builder.Property(revision => revision.Slug).HasMaxLength(PageSlug.MaximumLength).IsRequired();
        builder.Property(revision => revision.Markdown).IsRequired();
        builder.Property(revision => revision.SortKey).HasMaxLength(12).IsRequired();
        builder.Property(revision => revision.DocumentType).HasConversion<short>().IsRequired();
        builder.Property(revision => revision.DocumentStatus).HasConversion<short>().IsRequired();
        builder.Property(revision => revision.ContentHash).HasMaxLength(64).IsRequired();
        builder.Property(revision => revision.ChangeSummary).HasMaxLength(1000);
        builder.Property(revision => revision.CreatedAt).IsRequired();

        builder.HasIndex(revision => new { revision.PageId, revision.RevisionNumber }).IsUnique();
        builder.HasIndex(revision => revision.CreatedAt);
    }
}
