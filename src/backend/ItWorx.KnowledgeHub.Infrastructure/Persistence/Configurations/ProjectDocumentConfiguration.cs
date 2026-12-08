using ItWorx.KnowledgeHub.Domain.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ItWorx.KnowledgeHub.Infrastructure.Persistence.Configurations;

public sealed class ProjectDocumentConfiguration : IEntityTypeConfiguration<ProjectDocument>
{
    public void Configure(EntityTypeBuilder<ProjectDocument> builder)
    {
        builder.ToTable("project_documents");
        builder.HasKey(document => document.Id);

        builder.Property(document => document.Role).HasColumnName("role").HasConversion<short>().IsRequired();
        builder.Property(document => document.LinkedBy).HasColumnName("linked_by").IsRequired();
        builder.Property(document => document.CreatedAt).HasColumnName("created_at").IsRequired();

        builder.HasIndex(document => new { document.ProjectId, document.PageId, document.Role }).IsUnique();
        builder.HasIndex(document => document.PageId);
    }
}
