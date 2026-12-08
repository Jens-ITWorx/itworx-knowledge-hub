using ItWorx.KnowledgeHub.Domain.Attachments;
using ItWorx.KnowledgeHub.Domain.Automation;
using ItWorx.KnowledgeHub.Domain.Decisions;
using ItWorx.KnowledgeHub.Domain.Identity;
using ItWorx.KnowledgeHub.Domain.Infrastructure;
using ItWorx.KnowledgeHub.Domain.Ingestion;
using ItWorx.KnowledgeHub.Domain.Jobs;
using ItWorx.KnowledgeHub.Domain.Knowledge;
using ItWorx.KnowledgeHub.Domain.Migration;
using ItWorx.KnowledgeHub.Domain.PersonalKnowledge;
using ItWorx.KnowledgeHub.Domain.Platform;
using ItWorx.KnowledgeHub.Domain.Projects;
using ItWorx.KnowledgeHub.Domain.Runbooks;
using ItWorx.KnowledgeHub.Domain.Sources;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace ItWorx.KnowledgeHub.Infrastructure.Persistence;

/// <summary>
/// The single EF Core context for the modular monolith (see docs/06-system-architecture.md
/// — modules share infrastructure composition but must not mutate each other's tables
/// through ad hoc access; that boundary is enforced by convention through the
/// Application-layer repository ports, not by splitting contexts).
/// </summary>
public sealed class KnowledgeHubDbContext(DbContextOptions<KnowledgeHubDbContext> options)
    : IdentityUserContext<ApplicationUser, Guid>(options)
{
    public DbSet<Installation> Installations => Set<Installation>();

    public DbSet<Workspace> Workspaces => Set<Workspace>();

    public DbSet<WorkspaceMembership> WorkspaceMemberships => Set<WorkspaceMembership>();

    public DbSet<UserPreferences> UserPreferences => Set<UserPreferences>();

    public DbSet<PlatformSettings> PlatformSettings => Set<PlatformSettings>();

    public DbSet<BackgroundJob> BackgroundJobs => Set<BackgroundJob>();

    public DbSet<BackgroundJobItem> BackgroundJobItems => Set<BackgroundJobItem>();

    public DbSet<RecoveryTokenEntity> RecoveryTokens => Set<RecoveryTokenEntity>();

    public DbSet<AuditEventEntity> AuditEvents => Set<AuditEventEntity>();

    public DbSet<Page> Pages => Set<Page>();

    public DbSet<PageRevision> PageRevisions => Set<PageRevision>();

    public DbSet<Draft> Drafts => Set<Draft>();

    public DbSet<PersonalFavorites> PersonalFavorites => Set<PersonalFavorites>();

    public DbSet<FavoritePage> FavoritePages => Set<FavoritePage>();

    public DbSet<TagOperation> TagOperations => Set<TagOperation>();

    public DbSet<TagOperationItem> TagOperationItems => Set<TagOperationItem>();

    public DbSet<BranchOperation> BranchOperations => Set<BranchOperation>();

    public DbSet<BranchOperationItem> BranchOperationItems => Set<BranchOperationItem>();

    public DbSet<GitDocumentSource> GitDocumentSources => Set<GitDocumentSource>();

    public DbSet<GitDocumentLink> GitDocumentLinks => Set<GitDocumentLink>();

    public DbSet<RecentPageVisit> RecentPageVisits => Set<RecentPageVisit>();

    public DbSet<PageLink> PageLinks => Set<PageLink>();

    public DbSet<PageCreationSession> PageCreationSessions => Set<PageCreationSession>();

    public DbSet<AttachmentBlob> AttachmentBlobs => Set<AttachmentBlob>();

    public DbSet<AttachmentReference> AttachmentReferences => Set<AttachmentReference>();

    public DbSet<AttachmentUsage> AttachmentUsages => Set<AttachmentUsage>();

    public DbSet<ImportJob> ImportJobs => Set<ImportJob>();

    public DbSet<ImportItem> ImportItems => Set<ImportItem>();

    public DbSet<ImportProvenance> ImportProvenances => Set<ImportProvenance>();

    public DbSet<Project> Projects => Set<Project>();

    public DbSet<ProjectDocument> ProjectDocuments => Set<ProjectDocument>();

    public DbSet<ProjectUpdate> ProjectUpdates => Set<ProjectUpdate>();

    public DbSet<ProjectMilestone> ProjectMilestones => Set<ProjectMilestone>();

    public DbSet<DecisionRecord> DecisionRecords => Set<DecisionRecord>();

    public DbSet<RunbookProfile> RunbookProfiles => Set<RunbookProfile>();

    public DbSet<ServiceAccount> ServiceAccounts => Set<ServiceAccount>();

    public DbSet<ServiceAccountToken> ServiceAccountTokens => Set<ServiceAccountToken>();

    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    public DbSet<IdempotencyRecord> IdempotencyRecords => Set<IdempotencyRecord>();

    public DbSet<IngestionProposal> IngestionProposals => Set<IngestionProposal>();

    public DbSet<IngestionProposalRevision> IngestionProposalRevisions => Set<IngestionProposalRevision>();

    public DbSet<IngestionProposalSource> IngestionProposalSources => Set<IngestionProposalSource>();

    public DbSet<InventorySnapshot> InventorySnapshots => Set<InventorySnapshot>();

    public DbSet<InfrastructureHost> InfrastructureHosts => Set<InfrastructureHost>();

    public DbSet<InfrastructureService> InfrastructureServices => Set<InfrastructureService>();

    public DbSet<ServiceComponent> ServiceComponents => Set<ServiceComponent>();

    public DbSet<InfrastructureEndpoint> InfrastructureEndpoints => Set<InfrastructureEndpoint>();

    public DbSet<InfrastructureNetwork> InfrastructureNetworks => Set<InfrastructureNetwork>();

    public DbSet<InfrastructureVolume> InfrastructureVolumes => Set<InfrastructureVolume>();

    public DbSet<InfrastructureDatabase> InfrastructureDatabases => Set<InfrastructureDatabase>();

    public DbSet<ServiceDependency> ServiceDependencies => Set<ServiceDependency>();

    public DbSet<HealthObservation> HealthObservations => Set<HealthObservation>();

    public DbSet<DeploymentReference> DeploymentReferences => Set<DeploymentReference>();

    public DbSet<BackupCoverage> BackupCoverages => Set<BackupCoverage>();

    public DbSet<EditorialProfile> EditorialProfiles => Set<EditorialProfile>();

    public DbSet<ManualOverride> ManualOverrides => Set<ManualOverride>();

    public DbSet<InventoryChange> InventoryChanges => Set<InventoryChange>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        // IdentityUserContext's own OnModelCreating calls ToTable(...) with PascalCase
        // names explicitly, which the snake_case naming convention (applied via
        // UseSnakeCaseNamingConvention) cannot override by convention alone. Rename
        // explicitly so every table in the schema follows the documented snake_case
        // convention (docs/08-database-schema.md).
        builder.Entity<ApplicationUser>(entity => entity.ToTable("users"));
        builder.Entity<IdentityUserClaim<Guid>>(entity => entity.ToTable("user_claims"));
        builder.Entity<IdentityUserLogin<Guid>>(entity => entity.ToTable("user_logins"));
        builder.Entity<IdentityUserToken<Guid>>(entity => entity.ToTable("user_tokens"));

        builder.ApplyConfigurationsFromAssembly(typeof(KnowledgeHubDbContext).Assembly);

        // Source-managed service facts share behaviour in the domain but are stored in
        // dedicated typed tables. TPC avoids a sparse discriminator table while keeping
        // one fact provenance contract across components, ports, storage and databases.
        builder.Entity<ServiceFactEntity>().UseTpcMappingStrategy();
    }
}
