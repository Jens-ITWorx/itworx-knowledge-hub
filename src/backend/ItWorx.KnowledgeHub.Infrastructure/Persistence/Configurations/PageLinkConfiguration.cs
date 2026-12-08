using ItWorx.KnowledgeHub.Domain.Knowledge;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ItWorx.KnowledgeHub.Infrastructure.Persistence.Configurations;

public sealed class PageLinkConfiguration : IEntityTypeConfiguration<PageLink>
{
    public void Configure(EntityTypeBuilder<PageLink> builder)
    {
        builder.ToTable("page_links");
        builder.HasKey(link => link.Id);

        builder.Property(link => link.TargetText).HasMaxLength(PageTitle.MaximumLength).IsRequired();
        builder.Property(link => link.DisplayLabel).HasMaxLength(PageTitle.MaximumLength);
        builder.Property(link => link.ResolutionState).HasConversion<short>().IsRequired();

        builder.HasIndex(link => new { link.SourcePageId, link.OccurrenceIndex }).IsUnique();
        builder.HasIndex(link => link.TargetPageId);
    }
}
