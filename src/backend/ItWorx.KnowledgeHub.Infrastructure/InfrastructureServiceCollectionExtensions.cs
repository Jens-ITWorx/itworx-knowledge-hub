using System.Reflection;
using ItWorx.KnowledgeHub.Application.Attachments;
using ItWorx.KnowledgeHub.Application.Audit;
using ItWorx.KnowledgeHub.Application.Automation;
using ItWorx.KnowledgeHub.Application.Decisions;
using ItWorx.KnowledgeHub.Application.Identity;
using ItWorx.KnowledgeHub.Application.Infrastructure;
using ItWorx.KnowledgeHub.Application.Ingestion;
using ItWorx.KnowledgeHub.Application.Jobs;
using ItWorx.KnowledgeHub.Application.Knowledge;
using ItWorx.KnowledgeHub.Application.Knowledge.UseCases;
using ItWorx.KnowledgeHub.Application.Migration;
using ItWorx.KnowledgeHub.Application.Operations;
using ItWorx.KnowledgeHub.Application.PersonalKnowledge;
using ItWorx.KnowledgeHub.Application.Projects;
using ItWorx.KnowledgeHub.Application.Runbooks;
using ItWorx.KnowledgeHub.Application.Sources;
using ItWorx.KnowledgeHub.Application.UnifiedSearch;
using ItWorx.KnowledgeHub.Infrastructure.Attachments;
using ItWorx.KnowledgeHub.Infrastructure.Audit;
using ItWorx.KnowledgeHub.Infrastructure.Automation;
using ItWorx.KnowledgeHub.Infrastructure.Decisions;
using ItWorx.KnowledgeHub.Infrastructure.Identity;
using ItWorx.KnowledgeHub.Infrastructure.InfrastructureKnowledge;
using ItWorx.KnowledgeHub.Infrastructure.Ingestion;
using ItWorx.KnowledgeHub.Infrastructure.Jobs;
using ItWorx.KnowledgeHub.Infrastructure.Knowledge;
using ItWorx.KnowledgeHub.Infrastructure.LeafWiki;
using ItWorx.KnowledgeHub.Infrastructure.Operations;
using ItWorx.KnowledgeHub.Infrastructure.Persistence;
using ItWorx.KnowledgeHub.Infrastructure.PersonalKnowledge;
using ItWorx.KnowledgeHub.Infrastructure.Projects;
using ItWorx.KnowledgeHub.Infrastructure.Runbooks;
using ItWorx.KnowledgeHub.Infrastructure.Sources;
using ItWorx.KnowledgeHub.Infrastructure.UnifiedSearch;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ItWorx.KnowledgeHub.Infrastructure;

public static class InfrastructureServiceCollectionExtensions
{
    public static IServiceCollection AddKnowledgeHubInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        // Deliberately lazy (a DI factory delegate, not a value computed eagerly right
        // here): AddKnowledgeHubInfrastructure runs synchronously during service
        // *registration*, before WebApplicationFactory-based tests have layered their
        // KnowledgeHub:Database:* configuration overrides onto the (still-mutable)
        // ConfigurationManager — that only happens as part of the host actually
        // building. Reading `configuration["..."]` eagerly here silently captured the
        // pre-override defaults (localhost/empty password) once for the whole
        // application lifetime; every real request then failed to authenticate. Found
        // via every IntegrationTests class failing identically at startup, not by
        // inspection. Resolving IConfiguration from the container inside the factory
        // instead defers the read until first use, well after the host is fully built.
        services.AddSingleton(provider =>
            new DatabaseConnectionOptions(DatabaseConnectionStringFactory.Build(provider.GetRequiredService<IConfiguration>())));

        services.TryAddSingleton<PlatformMetrics>();
        services.AddScoped<IOperationalTelemetryReader, OperationalTelemetryReader>();
        services.AddScoped<IBackgroundJobRepository, BackgroundJobRepository>();
        services.AddSingleton<DatabaseMetricsInterceptor>();
        services.AddDbContext<KnowledgeHubDbContext>((provider, options) => options
            .UseNpgsql(provider.GetRequiredService<DatabaseConnectionOptions>().ConnectionString, npgsql => npgsql.MigrationsAssembly(
                typeof(KnowledgeHubDbContext).Assembly.GetName().Name))
            .UseSnakeCaseNamingConvention()
            .AddInterceptors(provider.GetRequiredService<DatabaseMetricsInterceptor>()));

        services.AddHttpContextAccessor();

        services.AddIdentityCore<ApplicationUser>(options =>
            {
                options.Password.RequiredLength = 12;
                options.Password.RequireDigit = false;
                options.Password.RequireLowercase = false;
                options.Password.RequireUppercase = false;
                options.Password.RequireNonAlphanumeric = false;
                options.Password.RequiredUniqueChars = 4;

                options.Lockout.AllowedForNewUsers = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);

                options.User.RequireUniqueEmail = true;

                // Repurposed to gate on ApplicationUser.Enabled rather than e-mail
                // confirmation — see EnabledAccountConfirmation.
                options.SignIn.RequireConfirmedAccount = true;
            })
            .AddEntityFrameworkStores<KnowledgeHubDbContext>()
            .AddDefaultTokenProviders()
            .AddSignInManager();

        // Registered after AddIdentityCore so it wins over the default
        // DefaultUserConfirmation<TUser> that AddIdentityCore adds with TryAdd.
        services.AddScoped<IUserConfirmation<ApplicationUser>, EnabledAccountConfirmation>();

        services.TryAddSingleton(TimeProvider.System);

        services.AddSingleton(_ => new InstallationDefaults(
            ProductVersion: Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "0.0.0",
            SchemaVersion: "m7",
            PrimaryLocale: configuration["KnowledgeHub:PrimaryLocale"] ?? "nl-BE",
            TimeZone: configuration["KnowledgeHub:TimeZone"] ?? "Europe/Brussels"));


        services.AddScoped<IInstallationRepository, InstallationRepository>();
        services.AddScoped<IWorkspaceRepository, WorkspaceRepository>();
        services.AddScoped<IWorkspaceMembershipRepository, WorkspaceMembershipRepository>();
        services.AddScoped<IUserAccountManager, UserAccountManager>();
        services.AddSingleton<ExternalLoginSettings>();
        services.AddScoped<IExternalLoginManager, ExternalLoginManager>();
        services.AddScoped<IRecoveryTokenService, RecoveryTokenService>();
        services.AddScoped<IAuditEventRecorder, AuditEventRecorder>();
        services.AddScoped<IAuditEventReader, AuditEventReader>();
        services.AddScoped<IActivityEventReader, AuditEventReader>();

        services.AddScoped<IPageRepository, PageRepository>();
        services.AddScoped<ITagCurationRepository, TagCurationRepository>();
        services.AddScoped<IBranchOperationRepository, BranchOperationRepository>();
        services.AddScoped<IGitDocumentSourceRepository, GitDocumentSourceRepository>();
        services.AddSingleton<GiteaSettings>();
        services.AddScoped<IGitRepositoryReader, GiteaRepositoryReader>();
        // Never follow redirects: the token must only ever reach the configured host.
        services.AddHttpClient(GiteaRepositoryReader.HttpClientName, client => client.Timeout = TimeSpan.FromSeconds(30))
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
        services.AddScoped<IPageReviewQueueReader, PageReviewQueueReader>();
        services.AddScoped<IIngestionProposalRepository, IngestionProposalRepository>();
        services.AddScoped<IIngestionSourceRetentionRepository, IngestionProposalRepository>();
        services.AddScoped<IPageCreationSessionRepository, PageCreationSessionRepository>();
        services.AddSingleton(provider => new PageCreationSessionOptions
        {
            Lifespan = TimeSpan.FromHours(
                provider.GetRequiredService<IConfiguration>().GetValue<double?>(
                    "KnowledgeHub:Knowledge:StagingSessionLifetimeHours") ?? 24)
        });
        services.AddSingleton(provider =>
        {
            var config = provider.GetRequiredService<IConfiguration>();
            return new StagingSessionCleanupOptions
            {
                Enabled = config.GetValue<bool?>("KnowledgeHub:Knowledge:StagingCleanup:Enabled") ?? true,
                Interval = TimeSpan.FromSeconds(
                    config.GetValue<double?>("KnowledgeHub:Knowledge:StagingCleanup:IntervalSeconds") ?? 900),
                BatchSize = config.GetValue<int?>("KnowledgeHub:Knowledge:StagingCleanup:BatchSize") ?? 200
            };
        });
        services.AddSingleton<StagingCleanupStatusTracker>();
        services.AddSingleton(provider =>
        {
            var config = provider.GetRequiredService<IConfiguration>();
            return new RagPublicationOptions
            {
                PrimaryLocale = config["KnowledgeHub:PrimaryLocale"] ?? "nl-BE",
                BaseUrl = config["KnowledgeHub:BaseUrl"] ?? "http://localhost:1240"
            };
        });
        services.AddScoped<IDraftRepository, DraftRepository>();
        services.AddScoped<IPersonalKnowledgeRepository, PersonalKnowledgeRepository>();
        services.AddScoped<ISearchRepository, SearchRepository>();
        services.AddScoped<IUnifiedSearchRepository, UnifiedSearchRepository>();
        services.AddSingleton<IMarkdownRenderer, MarkdownRenderer>();
        services.AddSingleton<ITemplateProvider, TemplateProvider>();
        services.AddScoped<LinkResolutionService>();

        services.AddSingleton<IAttachmentBlobStore>(
            _ => new FileSystemAttachmentBlobStore(ResolveAttachmentsDirectory(configuration)));
        services.AddSingleton<IContentSignatureDetector, ContentSignatureDetector>();
        services.AddScoped<IAttachmentRepository, AttachmentRepository>();
        services.AddSingleton<AttachmentContentLock>();
        services.AddScoped<OrphanedBlobGarbageCollector>();

        services.AddScoped<IImportRepository, ImportRepository>();
        services.AddScoped<IPageRollbackRepository, PageRollbackRepository>();
        services.AddScoped<ISourceBatchPurgeRepository, SourceBatchPurgeRepository>();
        services.AddScoped<ILeafWikiSourceReader, FileSystemLeafWikiSourceReader>();
        // The catalog resolves scoped adapters (including the SQLite reader).
        // Keep it scoped so request-time preflight never resolves them from the
        // root provider or holds a reader beyond its request scope.
        services.AddScoped<ILeafWikiAdapterCatalog>(
            provider => new LeafWikiAdapterCatalog(
            [
                // A database-backed adapter is preferred when both could apply: it can
                // recover more metadata (tags, authoritative hierarchy) than the
                // filesystem-only fallback.
                provider.GetRequiredService<SyntheticSqliteAdapter>(),
                // A version-validated LeafWiki export beats the generic Markdown
                // fallback: it recovers the authoritative page titles and the author's
                // own sibling order, which the fallback cannot see at all. It refuses
                // to apply to anything that is not really a v5 export, so the fallback
                // still handles every other source.
                provider.GetRequiredService<LeafWikiV5FilesystemAdapter>(),
                provider.GetRequiredService<FilesystemMarkdownAdapter>()
            ]));
        services.AddScoped<FilesystemMarkdownAdapter>();
        services.AddScoped<LeafWikiV5FilesystemAdapter>();
        services.AddScoped<SyntheticSqliteAdapter>();
        // Also registered as ILeafWikiAdapter so ExecuteImportUseCase's
        // IEnumerable<ILeafWikiAdapter> dependency (it looks the job's recorded
        // adapter up by name, rather than going through the catalog's
        // preference-ordered selection again) resolves both.
        services.AddScoped<ILeafWikiAdapter>(provider => provider.GetRequiredService<SyntheticSqliteAdapter>());
        services.AddScoped<ILeafWikiAdapter>(provider => provider.GetRequiredService<LeafWikiV5FilesystemAdapter>());
        services.AddScoped<ILeafWikiAdapter>(provider => provider.GetRequiredService<FilesystemMarkdownAdapter>());

        services.AddScoped<IProjectRepository, ProjectRepository>();
        services.AddScoped<IDecisionRepository, DecisionRepository>();
        services.AddScoped<IRunbookRepository, RunbookRepository>();
        services.AddScoped<IInfrastructureRepository, InfrastructureRepository>();

        services.AddScoped<IServiceAccountRepository, ServiceAccountRepository>();
        services.AddScoped<IOutboxRepository, OutboxRepository>();
        services.AddScoped<IIdempotencyStore, IdempotencyStore>();
        services.AddSingleton<IServiceAccountTokenIssuer, ServiceAccountTokenIssuer>();

        services.AddSingleton(provider =>
        {
            var resolvedConfiguration = provider.GetRequiredService<IConfiguration>();
            return new BackupPaths(
                ResolveBackupsDirectory(resolvedConfiguration),
                ResolveAttachmentsDirectory(resolvedConfiguration),
                ResolveKeysDirectory(resolvedConfiguration));
        });
        services.AddSingleton<IBackupEvidenceStore, FileBackupEvidenceStore>();
        services.AddSingleton<IBackupService>(provider => new PostgresBackupService(
            provider.GetRequiredService<DatabaseConnectionOptions>(),
            provider.GetRequiredService<BackupPaths>(),
            provider.GetRequiredService<InstallationDefaults>(),
            provider.GetRequiredService<TimeProvider>(),
            configuration.GetValue<int?>("KnowledgeHub:Backup:RetainedCount") ?? 14));
        services.AddSingleton<IRestoreService, PostgresRestoreService>();
        services.AddHealthChecks()
            .AddCheck<DatabaseHealthCheck>("database")
            .AddCheck<StorageHealthCheck>("storage");

        services.AddSingleton(_ => new ReleaseManifestReader(ResolveReleaseManifestPath(configuration)));

        return services;
    }

    private static string ResolveAttachmentsDirectory(IConfiguration configuration) =>
        configuration["KnowledgeHub:Paths:Attachments"]
        ?? Path.Combine(AppContext.BaseDirectory, "attachments-data");

    private static string ResolveBackupsDirectory(IConfiguration configuration) =>
        configuration["KnowledgeHub:Paths:Backups"]
        ?? Path.Combine(AppContext.BaseDirectory, "backups-data");

    private static string ResolveKeysDirectory(IConfiguration configuration) =>
        configuration["KnowledgeHub:Paths:Keys"]
        ?? Path.Combine(AppContext.BaseDirectory, "keys-data");

    private static string ResolveReleaseManifestPath(IConfiguration configuration) =>
        configuration["KnowledgeHub:Paths:ReleaseManifest"]
        ?? Path.Combine(AppContext.BaseDirectory, "release-manifest.json");
}
