using ItWorx.KnowledgeHub.Domain.Identity;
using ItWorx.KnowledgeHub.Domain.Jobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ItWorx.KnowledgeHub.Infrastructure.Persistence.Configurations;

public sealed class BackgroundJobConfiguration : IEntityTypeConfiguration<BackgroundJob>
{
    public void Configure(EntityTypeBuilder<BackgroundJob> builder)
    {
        builder.ToTable("background_jobs", table => table.HasCheckConstraint(
            "ck_background_jobs_counts",
            "total >= 0 AND processed >= 0 AND succeeded >= 0 AND skipped >= 0 AND failed >= 0 AND processed <= total"));
        builder.HasKey(job => job.Id);
        builder.Property(job => job.Type).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(job => job.Status).HasConversion<string>().HasMaxLength(32).IsRequired().IsConcurrencyToken();
        builder.Property(job => job.LeaseToken).IsConcurrencyToken();
        builder.Property(job => job.PayloadJson).HasColumnType("jsonb").IsRequired();
        builder.Property(job => job.ResultJson).HasColumnType("jsonb");
        builder.Property(job => job.ErrorsJson).HasColumnType("jsonb").IsRequired();
        builder.Property(job => job.IdempotencyKeyHash).HasMaxLength(64).IsRequired();
        builder.Property(job => job.PayloadHash).HasMaxLength(64).IsRequired();
        builder.Property(job => job.CorrelationId).HasMaxLength(128);
        builder.Property(job => job.AttemptCount).HasDefaultValue(0);
        builder.Property(job => job.Version).HasDefaultValue(1L).IsConcurrencyToken();
        builder.HasOne<Workspace>().WithMany().HasForeignKey(job => job.WorkspaceId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(job => job.ActorId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(job => new { job.WorkspaceId, job.ActorId, job.IdempotencyKeyHash }).IsUnique()
            .HasDatabaseName("ux_background_jobs_idempotency");
        builder.HasIndex(job => new { job.WorkspaceId, job.CreatedAt }).IsDescending(false, true)
            .HasDatabaseName("ix_background_jobs_workspace_created");
        builder.HasIndex(job => new { job.Status, job.NextAttemptAt, job.CreatedAt })
            .HasDatabaseName("ix_background_jobs_queue");
        builder.HasIndex(job => new { job.Status, job.LeaseUntil })
            .HasDatabaseName("ix_background_jobs_lease");
    }
}

public sealed class BackgroundJobItemConfiguration : IEntityTypeConfiguration<BackgroundJobItem>
{
    public void Configure(EntityTypeBuilder<BackgroundJobItem> builder)
    {
        builder.ToTable("background_job_items");
        builder.HasKey(item => item.Ordinal);
        builder.Property(item => item.Ordinal).UseIdentityByDefaultColumn();
        builder.Property(item => item.State).HasConversion<string>().HasMaxLength(24).IsRequired();
        builder.HasOne<BackgroundJob>().WithMany().HasForeignKey(item => item.JobId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<ItWorx.KnowledgeHub.Domain.Knowledge.Page>().WithMany().HasForeignKey(item => item.PageId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(item => new { item.JobId, item.PageId }).IsUnique()
            .HasDatabaseName("ux_background_job_items_page");
        builder.HasIndex(item => new { item.JobId, item.State, item.Ordinal })
            .HasDatabaseName("ix_background_job_items_queue");
    }
}
