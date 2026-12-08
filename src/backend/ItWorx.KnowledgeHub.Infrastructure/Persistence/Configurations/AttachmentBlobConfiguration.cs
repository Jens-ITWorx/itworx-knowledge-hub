using ItWorx.KnowledgeHub.Domain.Attachments;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ItWorx.KnowledgeHub.Infrastructure.Persistence.Configurations;

public sealed class AttachmentBlobConfiguration : IEntityTypeConfiguration<AttachmentBlob>
{
    public void Configure(EntityTypeBuilder<AttachmentBlob> builder)
    {
        builder.ToTable("attachment_blobs");
        builder.HasKey(blob => blob.Sha256);

        builder.Property(blob => blob.Sha256).HasColumnName("sha256").HasMaxLength(64).IsRequired();
        builder.Property(blob => blob.ByteLength).IsRequired();
        builder.Property(blob => blob.DetectedMediaType).HasMaxLength(255).IsRequired();
        builder.Property(blob => blob.DeliveryPolicy).HasConversion<short>().IsRequired();
        builder.Property(blob => blob.StorageState).HasConversion<short>().IsRequired();
        builder.Property(blob => blob.CreatedAt).IsRequired();
    }
}
