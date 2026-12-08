using ItWorx.KnowledgeHub.Domain.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ItWorx.KnowledgeHub.Infrastructure.Persistence.Configurations;

public sealed class ServiceFactEntityConfiguration : IEntityTypeConfiguration<ServiceFactEntity>
{
    public void Configure(EntityTypeBuilder<ServiceFactEntity> builder)
    {
        builder.HasKey(fact => fact.Id);
        builder.Property(fact => fact.SourceKey).HasMaxLength(500).IsRequired();
        builder.Property(fact => fact.Confidence).HasConversion<short>().IsRequired();
        builder.Property(fact => fact.ObservedAt).IsRequired();
    }
}
public sealed class ServiceComponentConfiguration : IEntityTypeConfiguration<ServiceComponent>
{
    public void Configure(EntityTypeBuilder<ServiceComponent> builder)
    {
        builder.ToTable("service_components");
        builder.Property(component => component.Name).HasMaxLength(300).IsRequired();
        builder.Property(component => component.Kind).HasMaxLength(100).IsRequired();
        builder.Property(component => component.RuntimeId).HasMaxLength(500).IsRequired();
        builder.Property(component => component.Status).HasMaxLength(100).IsRequired();
        builder.Property(component => component.ImageReference).HasMaxLength(2000).IsRequired();
        AddFactIndexes(builder);
    }

    internal static void AddFactIndexes<T>(EntityTypeBuilder<T> builder) where T : ServiceFactEntity
    {
        builder.HasIndex(fact => new { fact.ServiceId, fact.SourceKey }).IsUnique();
        builder.HasIndex(fact => fact.LastSnapshotId);
    }
}

public sealed class InfrastructureEndpointConfiguration : IEntityTypeConfiguration<InfrastructureEndpoint>
{
    public void Configure(EntityTypeBuilder<InfrastructureEndpoint> builder)
    {
        builder.ToTable("infrastructure_endpoints");
        builder.Property(endpoint => endpoint.Scheme).HasMaxLength(20).IsRequired();
        builder.Property(endpoint => endpoint.Host).HasMaxLength(500).IsRequired();
        builder.Property(endpoint => endpoint.Url).HasMaxLength(2000).IsRequired();
        ServiceComponentConfiguration.AddFactIndexes(builder);
    }
}

public sealed class InfrastructureNetworkConfiguration : IEntityTypeConfiguration<InfrastructureNetwork>
{
    public void Configure(EntityTypeBuilder<InfrastructureNetwork> builder)
    {
        builder.ToTable("infrastructure_networks");
        builder.Property(network => network.Name).HasMaxLength(300).IsRequired();
        builder.Property(network => network.Driver).HasMaxLength(100).IsRequired();
        builder.Property(network => network.Scope).HasMaxLength(100).IsRequired();
        ServiceComponentConfiguration.AddFactIndexes(builder);
    }
}

public sealed class InfrastructureVolumeConfiguration : IEntityTypeConfiguration<InfrastructureVolume>
{
    public void Configure(EntityTypeBuilder<InfrastructureVolume> builder)
    {
        builder.ToTable("infrastructure_volumes");
        builder.Property(volume => volume.Name).HasMaxLength(500).IsRequired();
        builder.Property(volume => volume.MountPath).HasMaxLength(2000).IsRequired();
        builder.Property(volume => volume.StorageClass).HasMaxLength(100).IsRequired();
        ServiceComponentConfiguration.AddFactIndexes(builder);
    }
}

public sealed class InfrastructureDatabaseConfiguration : IEntityTypeConfiguration<InfrastructureDatabase>
{
    public void Configure(EntityTypeBuilder<InfrastructureDatabase> builder)
    {
        builder.ToTable("infrastructure_databases");
        builder.Property(database => database.Name).HasMaxLength(300).IsRequired();
        builder.Property(database => database.Engine).HasMaxLength(100).IsRequired();
        builder.Property(database => database.Version).HasMaxLength(100).IsRequired();
        builder.Property(database => database.Host).HasMaxLength(500).IsRequired();
        ServiceComponentConfiguration.AddFactIndexes(builder);
    }
}

public sealed class ServiceDependencyConfiguration : IEntityTypeConfiguration<ServiceDependency>
{
    public void Configure(EntityTypeBuilder<ServiceDependency> builder)
    {
        builder.ToTable("service_dependencies");
        builder.Property(dependency => dependency.DependsOnSourceKey).HasMaxLength(500).IsRequired();
        builder.Property(dependency => dependency.Kind).HasMaxLength(100).IsRequired();
        builder.HasIndex(dependency => dependency.DependsOnServiceId);
        ServiceComponentConfiguration.AddFactIndexes(builder);
    }
}

public sealed class HealthObservationConfiguration : IEntityTypeConfiguration<HealthObservation>
{
    public void Configure(EntityTypeBuilder<HealthObservation> builder)
    {
        builder.ToTable("health_observations");
        builder.Property(observation => observation.State).HasConversion<short>().IsRequired();
        builder.Property(observation => observation.CheckKind).HasMaxLength(100).IsRequired();
        ServiceComponentConfiguration.AddFactIndexes(builder);
    }
}

public sealed class DeploymentReferenceConfiguration : IEntityTypeConfiguration<DeploymentReference>
{
    public void Configure(EntityTypeBuilder<DeploymentReference> builder)
    {
        builder.ToTable("deployment_references");
        builder.Property(deployment => deployment.RepositoryUrl).HasMaxLength(2000).IsRequired();
        builder.Property(deployment => deployment.Commit).HasMaxLength(200).IsRequired();
        builder.Property(deployment => deployment.ImageReference).HasMaxLength(2000).IsRequired();
        builder.Property(deployment => deployment.ImageDigest).HasMaxLength(500).IsRequired();
        ServiceComponentConfiguration.AddFactIndexes(builder);
    }
}

public sealed class BackupCoverageConfiguration : IEntityTypeConfiguration<BackupCoverage>
{
    public void Configure(EntityTypeBuilder<BackupCoverage> builder)
    {
        builder.ToTable("backup_coverages");
        builder.Property(backup => backup.Method).HasMaxLength(300).IsRequired();
        builder.Property(backup => backup.Schedule).HasMaxLength(300).IsRequired();
        ServiceComponentConfiguration.AddFactIndexes(builder);
    }
}
