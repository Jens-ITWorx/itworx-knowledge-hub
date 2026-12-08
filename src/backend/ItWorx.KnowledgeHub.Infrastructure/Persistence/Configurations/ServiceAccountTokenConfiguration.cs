using ItWorx.KnowledgeHub.Domain.Automation;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ItWorx.KnowledgeHub.Infrastructure.Persistence.Configurations;

public sealed class ServiceAccountTokenConfiguration : IEntityTypeConfiguration<ServiceAccountToken>
{
    public void Configure(EntityTypeBuilder<ServiceAccountToken> builder)
    {
        builder.ToTable("service_account_tokens");
        builder.HasKey(token => token.Id);

        builder.Ignore(token => token.Scopes);

        builder.Property(token => token.ServiceAccountId).HasColumnName("service_account_id").IsRequired();
        builder.Property(token => token.PublicId).HasColumnName("public_id").HasMaxLength(32).IsRequired();
        builder.Property(token => token.SecretHash).HasColumnName("secret_hash").HasMaxLength(64).IsRequired();
        builder.Property(token => token.ScopesValue).HasColumnName("scopes").HasColumnType("text[]").IsRequired();
        builder.Property(token => token.CreatedAt).HasColumnName("created_at").IsRequired();
        builder.Property(token => token.ExpiresAt).HasColumnName("expires_at");
        builder.Property(token => token.LastUsedAt).HasColumnName("last_used_at");
        builder.Property(token => token.RevokedAt).HasColumnName("revoked_at");

        builder.HasIndex(token => token.PublicId).IsUnique();
        builder.HasIndex(token => token.ServiceAccountId);
    }
}
