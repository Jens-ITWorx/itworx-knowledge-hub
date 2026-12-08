using ItWorx.KnowledgeHub.Domain.Knowledge;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ItWorx.KnowledgeHub.Infrastructure.Persistence.Configurations;

public sealed class PageConfiguration : IEntityTypeConfiguration<Page>
{
    public void Configure(EntityTypeBuilder<Page> builder)
    {
        builder.ToTable("pages");
        builder.HasKey(page => page.Id);

        // Computed convenience wrappers over the persisted scalar columns below — not
        // themselves mapped.
        builder.Ignore(page => page.SortKey);
        builder.Ignore(page => page.Title);
        builder.Ignore(page => page.Slug);
        builder.Ignore(page => page.IsTrashed);
        builder.Ignore(page => page.Tags);

        builder.Property(page => page.SortKeyValue).HasColumnName("sort_key").HasMaxLength(12).IsRequired();
        builder.Property(page => page.TitleValue).HasColumnName("title").HasMaxLength(PageTitle.MaximumLength).IsRequired();
        builder.Property(page => page.SlugValue).HasColumnName("slug").HasMaxLength(PageSlug.MaximumLength).IsRequired();
        builder.Property(page => page.Markdown).IsRequired();
        builder.Property(page => page.DocumentType).HasConversion<short>().IsRequired();
        // M10 L08 content review metadata; all nullable, so existing pages migrate as
        // never reviewed rather than with a false review claim.
        builder.Ignore(page => page.IsReviewCurrent);
        builder.Property(page => page.DocumentStatus).HasConversion<short>().IsRequired();
        builder.Property(page => page.CurrentRevisionNumber).IsRequired();
        builder.Property(page => page.ContentHash).HasMaxLength(64).IsRequired();
        builder.Property(page => page.CreatedAt).IsRequired();
        builder.Property(page => page.UpdatedAt).IsRequired();
        builder.Property(page => page.TagsValue)
            .HasColumnName("tags")
            .HasColumnType("text[]")
            .IsRequired();

        // The weighted full-text search vector (docs/10-search-and-indexing.md) and its
        // GIN index, plus the pg_trgm extension/index used for typo-tolerant title
        // matching, are created via raw SQL in the migration
        // (AddDiscoveryAndSearch): a PostgreSQL GENERATED ALWAYS AS STORED column with
        // per-field setweight() calls has no equivalent in EF Core's fluent
        // HasGeneratedTsVectorColumn (which only supports one column, one weight).
        // Mapped here as an ignored shadow concept — the search repository queries it
        // through raw SQL, never through LINQ, so it does not need a C# property.

        // PostgreSQL's native system row-versioning column, configured as a shadow
        // property and used as the optimistic-concurrency token exposed to clients as
        // an ETag (docs/08-database-schema.md). There is no built-in Npgsql EF Core
        // helper for this in the installed provider version; this is the documented
        // manual pattern.
        builder.Property<uint>("xmin")
            .HasColumnName("xmin")
            .HasColumnType("xid")
            .ValueGeneratedOnAddOrUpdate()
            .IsConcurrencyToken();

        builder.HasIndex(page => new { page.WorkspaceId, page.ParentPageId, page.SortKeyValue, page.Id });
        builder.HasIndex(page => new { page.WorkspaceId, page.SlugValue });
        builder.HasIndex(page => new { page.WorkspaceId, page.TitleValue });
        // Search filters tags with PostgreSQL array containment (@>), which the
        // GIN array_ops operator class can use to narrow selective tag searches.
        builder.HasIndex(page => page.TagsValue)
            .HasDatabaseName("ix_pages_tags")
            .HasMethod("gin");
    }
}
