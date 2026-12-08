using ItWorx.KnowledgeHub.Domain.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ItWorx.KnowledgeHub.Infrastructure.Persistence.Configurations;

public sealed class EditorialProfileConfiguration : IEntityTypeConfiguration<EditorialProfile>
{
    public void Configure(EntityTypeBuilder<EditorialProfile> builder)
    {
        builder.ToTable("infrastructure_editorial_profiles");
        builder.HasKey(profile => profile.Id);
        builder.Property(profile => profile.TargetKind).HasConversion<short>().IsRequired();
        builder.Property(profile => profile.DisplayName).HasMaxLength(300).IsRequired();
        builder.Property(profile => profile.Summary).HasMaxLength(4000).IsRequired();
        builder.Property(profile => profile.Category).HasMaxLength(200).IsRequired();
        builder.Property(profile => profile.Purpose).HasMaxLength(4000).IsRequired();
        builder.Property(profile => profile.RepositoryUrl).HasMaxLength(2000).IsRequired();
        builder.Property(profile => profile.LiveUrl).HasMaxLength(2000).IsRequired();
        builder.Property(profile => profile.BackupStatus).HasMaxLength(300).IsRequired();
        builder.Property(profile => profile.MonitoringUrl).HasMaxLength(2000).IsRequired();
        builder.Property(profile => profile.MaintenanceNotes).IsRequired();
        builder.Property(profile => profile.KnownRisks).IsRequired();
        builder.Property(profile => profile.UpdateProcedure).IsRequired();
        builder.Property(profile => profile.RollbackProcedure).IsRequired();
        builder.Property(profile => profile.TagsValue).HasColumnName("tags").HasColumnType("text[]").IsRequired();
        builder.Ignore(profile => profile.Tags);
        builder.Property(profile => profile.CreatedAt).IsRequired();
        builder.Property(profile => profile.UpdatedAt).IsRequired();
        builder.Property<uint>("xmin").HasColumnName("xmin").HasColumnType("xid").ValueGeneratedOnAddOrUpdate().IsConcurrencyToken();
        builder.HasIndex(profile => new { profile.WorkspaceId, profile.TargetKind, profile.TargetId }).IsUnique();
        builder.HasIndex(profile => new { profile.WorkspaceId, profile.IsFavorite });
    }
}

public sealed class ManualOverrideConfiguration : IEntityTypeConfiguration<ManualOverride>
{
    public void Configure(EntityTypeBuilder<ManualOverride> builder)
    {
        builder.ToTable("infrastructure_manual_overrides");
        builder.HasKey(manualOverride => manualOverride.Id);
        builder.Property(manualOverride => manualOverride.TargetKind).HasConversion<short>().IsRequired();
        builder.Property(manualOverride => manualOverride.FieldName).HasMaxLength(200).IsRequired();
        builder.Property(manualOverride => manualOverride.ValueJson).HasColumnType("jsonb").IsRequired();
        builder.Property(manualOverride => manualOverride.Reason).HasMaxLength(2000).IsRequired();
        builder.Property(manualOverride => manualOverride.CreatedAt).IsRequired();
        builder.Property(manualOverride => manualOverride.UpdatedAt).IsRequired();
        builder.HasIndex(manualOverride => new
        {
            manualOverride.WorkspaceId,
            manualOverride.TargetKind,
            manualOverride.TargetId,
            manualOverride.FieldName
        }).IsUnique();
    }
}
