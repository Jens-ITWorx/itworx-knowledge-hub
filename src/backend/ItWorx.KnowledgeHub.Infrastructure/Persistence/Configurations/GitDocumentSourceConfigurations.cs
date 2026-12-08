using ItWorx.KnowledgeHub.Domain.Identity;
using ItWorx.KnowledgeHub.Domain.Knowledge;
using ItWorx.KnowledgeHub.Domain.Sources;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ItWorx.KnowledgeHub.Infrastructure.Persistence.Configurations;

/// <summary>Gitea document sources and their per-file links (M13, ADR-045).</summary>
public sealed class GitDocumentSourceConfiguration : IEntityTypeConfiguration<GitDocumentSource>
{
    public void Configure(EntityTypeBuilder<GitDocumentSource> builder)
    {
        builder.ToTable("git_document_sources");
        builder.HasKey(source => source.Id);
        builder.Property(source => source.Id).ValueGeneratedNever();
        builder.Property(source => source.Repository).HasMaxLength(201).IsRequired();
        builder.Property(source => source.Branch).HasMaxLength(200);
        builder.Property(source => source.IncludePathsValue).HasColumnName("include_paths").IsRequired();
        builder.Ignore(source => source.IncludePaths);
        builder.Ignore(source => source.SourceKey);
        builder.Property(source => source.LastCommitSha).HasMaxLength(64);
        builder.Property(source => source.LastBranch).HasMaxLength(200);
        builder.Property(source => source.LastStatus).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(source => source.LastErrorCode).HasMaxLength(40);
        builder.Property(source => source.LastResultJson).HasColumnType("jsonb");
        builder.Property(source => source.Version).IsConcurrencyToken().IsRequired();

        builder.HasOne<Workspace>().WithMany().HasForeignKey(source => source.WorkspaceId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(source => source.CreatedBy).OnDelete(DeleteBehavior.Restrict);
        // A purged root page is recreated by the next sync.
        builder.HasOne<Page>().WithMany().HasForeignKey(source => source.RootPageId).OnDelete(DeleteBehavior.SetNull);
        builder.HasIndex(source => new { source.WorkspaceId, source.Repository }).IsUnique();
    }
}

public sealed class GitDocumentLinkConfiguration : IEntityTypeConfiguration<GitDocumentLink>
{
    public void Configure(EntityTypeBuilder<GitDocumentLink> builder)
    {
        builder.ToTable("git_document_links");
        builder.HasKey(link => new { link.SourceId, link.Path });
        builder.Property(link => link.Path).HasMaxLength(400).IsRequired();
        builder.Property(link => link.BlobSha).HasMaxLength(64).IsRequired();
        builder.Property(link => link.ManagedHash).HasMaxLength(64).IsRequired();
        builder.Property(link => link.CommitSha).HasMaxLength(64).IsRequired();
        builder.Property(link => link.State).HasConversion<string>().HasMaxLength(16).IsRequired();

        builder.HasOne<GitDocumentSource>().WithMany().HasForeignKey(link => link.SourceId).OnDelete(DeleteBehavior.Cascade);
        // A purged page drops its link; the next sync recreates the page if the file
        // still exists.
        builder.HasOne<Page>().WithMany().HasForeignKey(link => link.PageId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(link => link.PageId).IsUnique();
    }
}
