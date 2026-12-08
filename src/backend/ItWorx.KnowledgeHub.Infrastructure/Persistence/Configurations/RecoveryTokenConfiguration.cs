using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ItWorx.KnowledgeHub.Infrastructure.Persistence.Configurations;

public sealed class RecoveryTokenConfiguration : IEntityTypeConfiguration<RecoveryTokenEntity>
{
    public void Configure(EntityTypeBuilder<RecoveryTokenEntity> builder)
    {
        builder.ToTable("recovery_tokens");
        builder.HasKey(token => token.Id);

        builder.Property(token => token.VerifierHash).HasMaxLength(64).IsRequired();
        builder.Property(token => token.CreatedAt).IsRequired();
        builder.Property(token => token.ExpiresAt).IsRequired();

        builder.HasIndex(token => token.VerifierHash).IsUnique();
        builder.HasIndex(token => token.UserId);
    }
}
