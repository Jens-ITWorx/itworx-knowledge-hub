using ItWorx.KnowledgeHub.Domain.Identity;
using ItWorx.KnowledgeHub.Domain.Platform;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ItWorx.KnowledgeHub.Infrastructure.Persistence.Configurations;

public sealed class UserPreferencesConfiguration : IEntityTypeConfiguration<UserPreferences>
{
    public void Configure(EntityTypeBuilder<UserPreferences> builder)
    {
        builder.ToTable("user_preferences");
        builder.HasKey(preferences => new { preferences.WorkspaceId, preferences.UserId });

        builder.Property(preferences => preferences.Theme).HasMaxLength(16).IsRequired();
        builder.Property(preferences => preferences.Density).HasMaxLength(16).IsRequired();
        builder.Property(preferences => preferences.NavigationOrder).HasColumnType("text[]").IsRequired();
        builder.Property(preferences => preferences.DashboardWidgetOrder).HasColumnType("text[]").IsRequired();
        builder.Property(preferences => preferences.HiddenDashboardWidgets).HasColumnType("text[]").IsRequired();
        builder.Property(preferences => preferences.DefaultLandingPage).HasMaxLength(100).IsRequired();
        builder.Property(preferences => preferences.CatalogView).HasMaxLength(16).IsRequired();
        builder.Property(preferences => preferences.Version).IsConcurrencyToken().IsRequired();
        builder.Property(preferences => preferences.UpdatedAt).IsRequired();

        builder.HasOne<Workspace>().WithMany().HasForeignKey(preferences => preferences.WorkspaceId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(preferences => preferences.UserId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(preferences => preferences.UserId);
    }
}
