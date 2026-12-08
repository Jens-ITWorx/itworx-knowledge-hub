using ItWorx.KnowledgeHub.Domain.Attachments;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ItWorx.KnowledgeHub.Infrastructure.Persistence.Configurations;

public sealed class AttachmentReferenceConfiguration : IEntityTypeConfiguration<AttachmentReference>
{
    public void Configure(EntityTypeBuilder<AttachmentReference> builder)
    {
        builder.ToTable("attachment_references");
        builder.HasKey(reference => reference.Id);

        builder.Property(reference => reference.BlobSha256).HasColumnName("blob_sha256").HasMaxLength(64).IsRequired();
        builder.Property(reference => reference.OriginalFilename).HasMaxLength(SafeFilename.MaximumLength).IsRequired();
        builder.Property(reference => reference.Description).HasMaxLength(2000);
        builder.Property(reference => reference.AltText).HasMaxLength(500);
        builder.Property(reference => reference.Caption).HasMaxLength(500);
        builder.Property(reference => reference.CreatedAt).IsRequired();

        builder.HasOne<AttachmentBlob>()
            .WithMany()
            .HasForeignKey(reference => reference.BlobSha256)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(reference => new { reference.WorkspaceId, reference.BlobSha256 });
    }
}
