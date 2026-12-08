using ItWorx.KnowledgeHub.Domain.Automation;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ItWorx.KnowledgeHub.Infrastructure.Persistence.Configurations;

public sealed class ServiceAccountConfiguration : IEntityTypeConfiguration<ServiceAccount>
{
    public void Configure(EntityTypeBuilder<ServiceAccount> builder)
    {
        builder.ToTable("service_accounts");
        builder.HasKey(account => account.Id);

        builder.Property(account => account.Name).HasColumnName("name").HasMaxLength(200).IsRequired();
        builder.Property(account => account.Description).HasColumnName("description").HasMaxLength(2000).IsRequired();
        builder.Property(account => account.Enabled).HasColumnName("enabled").IsRequired();
        builder.Property(account => account.CreatedBy).HasColumnName("created_by").IsRequired();
        builder.Property(account => account.CreatedAt).HasColumnName("created_at").IsRequired();
        builder.Property(account => account.DisabledAt).HasColumnName("disabled_at");

        builder.HasIndex(account => new { account.WorkspaceId, account.Name });
    }
}
