using ItWorx.KnowledgeHub.Domain.Identity;
using ItWorx.KnowledgeHub.Domain.Knowledge;
using ItWorx.KnowledgeHub.Domain.PersonalKnowledge;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ItWorx.KnowledgeHub.Infrastructure.Persistence.Configurations;

/// <summary>Personal favourites (M10-A05): one versioned collection row per
/// workspace/user, deleted together with neither the workspace nor the user.</summary>
public sealed class PersonalFavoritesConfiguration : IEntityTypeConfiguration<PersonalFavorites>
{
    public void Configure(EntityTypeBuilder<PersonalFavorites> builder)
    {
        builder.ToTable("personal_favorites");
        builder.HasKey(collection => new { collection.WorkspaceId, collection.UserId });
        builder.Property(collection => collection.WorkspaceId).ValueGeneratedNever();
        builder.Property(collection => collection.UserId).ValueGeneratedNever();
        builder.Property(collection => collection.Version).IsConcurrencyToken().IsRequired();
        builder.Property(collection => collection.UpdatedAt).IsRequired();

        builder.HasMany(collection => collection.Items)
            .WithOne()
            .HasForeignKey(item => new { item.WorkspaceId, item.UserId })
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(collection => collection.Items).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasOne<Workspace>().WithMany().HasForeignKey(collection => collection.WorkspaceId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(collection => collection.UserId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(collection => collection.UserId);
    }
}

public sealed class FavoritePageConfiguration : IEntityTypeConfiguration<FavoritePage>
{
    public void Configure(EntityTypeBuilder<FavoritePage> builder)
    {
        builder.ToTable("favorite_pages");
        builder.HasKey(item => new { item.WorkspaceId, item.UserId, item.PageId });
        builder.Property(item => item.WorkspaceId).ValueGeneratedNever();
        builder.Property(item => item.UserId).ValueGeneratedNever();
        builder.Property(item => item.PageId).ValueGeneratedNever();
        builder.Property(item => item.FavoritedAt).IsRequired();

        // An administrative purge permanently removes a page; its favourites go with it.
        builder.HasOne<Page>().WithMany().HasForeignKey(item => item.PageId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(item => item.PageId);
    }
}

public sealed class RecentPageVisitConfiguration : IEntityTypeConfiguration<RecentPageVisit>
{
    public void Configure(EntityTypeBuilder<RecentPageVisit> builder)
    {
        builder.ToTable("recent_page_visits");
        builder.HasKey(visit => new { visit.WorkspaceId, visit.UserId, visit.PageId });
        builder.Property(visit => visit.WorkspaceId).ValueGeneratedNever();
        builder.Property(visit => visit.UserId).ValueGeneratedNever();
        builder.Property(visit => visit.PageId).ValueGeneratedNever();
        builder.Property(visit => visit.VisitedAt).IsRequired();

        builder.HasOne<Workspace>().WithMany().HasForeignKey(visit => visit.WorkspaceId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(visit => visit.UserId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Page>().WithMany().HasForeignKey(visit => visit.PageId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(visit => new { visit.WorkspaceId, visit.UserId, visit.VisitedAt, visit.PageId })
            .IsDescending(false, false, true, true);
        builder.HasIndex(visit => visit.PageId);
    }
}
