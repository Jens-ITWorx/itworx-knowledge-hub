using System.Diagnostics.Metrics;
using System.Reflection;
using System.Threading.RateLimiting;
using ItWorx.KnowledgeHub.Api.Authorization;
using ItWorx.KnowledgeHub.Api.Endpoints;
using ItWorx.KnowledgeHub.Api.Operations;
using ItWorx.KnowledgeHub.Api.Security;
using ItWorx.KnowledgeHub.Application.Attachments.UseCases;
using ItWorx.KnowledgeHub.Application.Automation.UseCases;
using ItWorx.KnowledgeHub.Application.Decisions.UseCases;
using ItWorx.KnowledgeHub.Application.Identity;
using ItWorx.KnowledgeHub.Application.Identity.UseCases;
using ItWorx.KnowledgeHub.Application.Infrastructure.UseCases;
using ItWorx.KnowledgeHub.Application.Ingestion;
using ItWorx.KnowledgeHub.Application.Ingestion.UseCases;
using ItWorx.KnowledgeHub.Application.Jobs;
using ItWorx.KnowledgeHub.Application.Jobs.UseCases;
using ItWorx.KnowledgeHub.Application.Knowledge.UseCases;
using ItWorx.KnowledgeHub.Application.Migration.UseCases;
using ItWorx.KnowledgeHub.Application.Operations.UseCases;
using ItWorx.KnowledgeHub.Application.PersonalKnowledge.UseCases;
using ItWorx.KnowledgeHub.Application.Platform;
using ItWorx.KnowledgeHub.Application.Platform.UseCases;
using ItWorx.KnowledgeHub.Application.Projects.UseCases;
using ItWorx.KnowledgeHub.Application.Runbooks.UseCases;
using ItWorx.KnowledgeHub.Application.Sources;
using ItWorx.KnowledgeHub.Application.UnifiedSearch;
using ItWorx.KnowledgeHub.Contracts.SystemInfo;
using ItWorx.KnowledgeHub.Domain.Automation;
using ItWorx.KnowledgeHub.Domain.Identity;
using ItWorx.KnowledgeHub.Infrastructure;
using ItWorx.KnowledgeHub.Infrastructure.Identity;
using ItWorx.KnowledgeHub.Infrastructure.Operations;
using ItWorx.KnowledgeHub.Infrastructure.Persistence;
using ItWorx.KnowledgeHub.Infrastructure.Platform;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;

var timeProvider = TimeProvider.System;
var startedAt = timeProvider.GetUtcNow();
var builder = WebApplication.CreateBuilder(args);

// The attachment use case accepts files up to 100 MiB. Kestrel's default request
// limit is only about 30 MB, which would terminate valid multipart uploads before
// they reach that policy. Keep the transport bounded while reserving one MiB for
// multipart headers and framing around the maximum-size file.
builder.WebHost.ConfigureKestrel(options =>
    options.Limits.MaxRequestBodySize = 101L * 1024 * 1024);

// Structured JSON logs to stdout/stderr in production for container log collection
// (docs/19-observability.md "Logging"). IncludeScopes surfaces the correlation ID
// CorrelationIdMiddleware attaches to every request. Framework categories are
// deliberately quieted relative to the app's own (Information stays default for
// everything else) — Microsoft.AspNetCore/EF Core's per-request/per-query chatter at
// Information level would otherwise dominate the log stream without adding
// operator value beyond what the correlation-scoped app logs already provide.
if (builder.Environment.IsProduction())
{
    builder.Logging.ClearProviders();
    builder.Logging.AddJsonConsole(options => options.IncludeScopes = true);
    builder.Logging.AddFilter("Microsoft.AspNetCore", LogLevel.Warning);
    builder.Logging.AddFilter("Microsoft.EntityFrameworkCore", LogLevel.Warning);
}

builder.Services.AddSingleton(timeProvider);
builder.Services.AddScoped<IUserPreferencesRepository, UserPreferencesRepository>();
builder.Services.AddScoped<PlatformSettingsRepository>();
builder.Services.AddScoped<IPlatformSettingsRepository>(provider => provider.GetRequiredService<PlatformSettingsRepository>());
builder.Services.AddScoped<IPlatformSettingsReader>(provider => provider.GetRequiredService<PlatformSettingsRepository>());
builder.Services.AddScoped<GetUserPreferencesUseCase>();
builder.Services.AddScoped<UpdateUserPreferencesUseCase>();
builder.Services.AddScoped<GetPlatformSettingsUseCase>();
builder.Services.AddScoped<UpdatePlatformSettingsUseCase>();
builder.Services.AddScoped<QueueBackgroundJobUseCase>();
builder.Services.AddScoped<CancelBackgroundJobUseCase>();
builder.Services.AddScoped<BackgroundJobQueries>();
builder.Services.AddSingleton(provider =>
{
    var options = new BackgroundJobsOptions();
    provider.GetRequiredService<IConfiguration>().GetSection("KnowledgeHub:Jobs").Bind(options);
    options.Validate();
    return options;
});
builder.Services.AddSingleton(provider =>
{
    var options = new BackupScheduleOptions();
    provider.GetRequiredService<IConfiguration>().GetSection(BackupScheduleOptions.SectionName).Bind(options);
    options.Validate();
    return options;
});
builder.Services.AddScoped<BackupScheduler>();
builder.Services.AddScoped<ItWorx.KnowledgeHub.Application.Sources.IDataSourceRepository, ItWorx.KnowledgeHub.Infrastructure.Sources.DataSourceRepository>();
builder.Services.AddScoped<ItWorx.KnowledgeHub.Application.Sources.DataSourceUseCases>();
builder.Services.AddOpenTelemetry()
    .ConfigureResource(resource => resource.AddService("itworx-knowledge-hub"))
    .WithMetrics(metrics =>
    {
        metrics.AddAspNetCoreInstrumentation()
            .AddMeter("ItWorx.KnowledgeHub.Ingestion", "ItWorx.KnowledgeHub.Platform", "System.Runtime");
        // OTLP is enabled only by an explicit operator endpoint. No default cloud destination.
        if (!string.IsNullOrWhiteSpace(builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]))
        {
            metrics.AddOtlpExporter();
        }
    });
builder.Services.AddSingleton(_ => new Meter("ItWorx.KnowledgeHub.Ingestion"));
builder.Services.AddSingleton<IngestionMetrics>();
builder.Services.AddProblemDetails(options =>
{
    options.CustomizeProblemDetails = context =>
    {
        if (context.HttpContext.Items.TryGetValue(CorrelationIdMiddleware.ItemKey, out var correlationId)
            && correlationId is string correlationIdValue)
        {
            context.ProblemDetails.Extensions["correlationId"] = correlationIdValue;
        }
    };
});

// Health checks (DatabaseHealthCheck, StorageHealthCheck) are registered inside
// AddKnowledgeHubInfrastructure, since both depend on Infrastructure-layer types.
builder.Services.AddKnowledgeHubInfrastructure(builder.Configuration);
builder.Services.AddOptions<IngestionProposalOptions>()
    .BindConfiguration(IngestionProposalOptions.SectionName);

// Without this, ASP.NET Core falls back to an ephemeral in-memory key repository
// (logged as a warning), which silently invalidates every session cookie, CSRF token
// and password-reset token on every container restart/redeploy. Keys persist to a
// dedicated mounted volume, outside the read-only application root
// (docs/12-auth-security.md — "data-protection keys persist outside the read-only
// root filesystem"; see docker-compose.yml's knowledge-hub-keys volume).
var keysPath = builder.Configuration["KnowledgeHub:Paths:Keys"]
    ?? Path.Combine(AppContext.BaseDirectory, "keys-data");
Directory.CreateDirectory(keysPath);
builder.Services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(keysPath));

// --- Authentication (cookie) -------------------------------------------------------
var authenticationBuilder = builder.Services.AddAuthentication(options =>
{
    options.DefaultScheme = IdentityConstants.ApplicationScheme;
    options.DefaultAuthenticateScheme = IdentityConstants.ApplicationScheme;
    options.DefaultChallengeScheme = IdentityConstants.ApplicationScheme;
    options.DefaultSignInScheme = IdentityConstants.ApplicationScheme;
});

// AddIdentityCookies (rather than a single AddCookie for only the application scheme)
// also registers the External/TwoFactorRememberMe/TwoFactorUserId cookie handlers that
// ASP.NET Core Identity's SignInManager.SignOutAsync() unconditionally signs out of —
// even though this product does not use external logins or two-factor authentication —
// so that a security-stamp-triggered forced sign-out does not itself throw.
authenticationBuilder.AddIdentityCookies(identityCookies =>
{
    // Holds only the provider identity between the OpenID Connect callback and the
    // completion endpoint (ADR-043); never a session by itself.
    identityCookies.ExternalCookie!.Configure(options =>
    {
        options.Cookie.Name = "ikh_ext";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        options.ExpireTimeSpan = TimeSpan.FromMinutes(5);
    });
    identityCookies.ApplicationCookie!.Configure(options =>
{
    options.Cookie.Name = "ikh_auth";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    // Upgraded to effectively "Always" once trusted reverse-proxy forwarded headers
    // mark the request as HTTPS (see ForwardedHeaders configuration below).
    options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
    // Configurable only so integration tests can prove the expiry behavior
    // deterministically and quickly, without waiting out the real 12-hour production
    // lifetime; the value is not intended to be tuned per deployment.
    var expireSeconds = builder.Configuration.GetValue<int?>("KnowledgeHub:Auth:CookieExpireSeconds");
    options.ExpireTimeSpan = expireSeconds is { } seconds
        ? TimeSpan.FromSeconds(seconds)
        : TimeSpan.FromHours(12);
    options.SlidingExpiration = false;
    options.Events.OnRedirectToLogin = context =>
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return Task.CompletedTask;
    };
    options.Events.OnRedirectToAccessDenied = context =>
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return Task.CompletedTask;
    };
    // Without this, ASP.NET Core Identity's security-stamp rotation (on password reset
    // or SetEnabledAsync's UpdateSecurityStampAsync call) would only be checked lazily
    // — this wires it into the cookie pipeline so it actually runs, combined with
    // ValidationInterval = TimeSpan.Zero below for "every request" enforcement.
    options.Events.OnValidatePrincipal = SecurityStampValidator.ValidatePrincipalAsync;
});
});

// Optional OpenID Connect sign-in, e.g. Authentik (ADR-043). Always registered; the
// options are resolved lazily from configuration so the feature can stay off without
// any provider being contacted.
authenticationBuilder.AddOpenIdConnect(ExternalLoginSettings.OidcScheme, "OpenID Connect", _ => { });
builder.Services.AddOptions<Microsoft.AspNetCore.Authentication.OpenIdConnect.OpenIdConnectOptions>(ExternalLoginSettings.OidcScheme)
    .Configure<ExternalLoginSettings>(ExternalLoginEndpoints.ConfigureOidc);

// A second, additional scheme for scoped service-account bearer tokens
// (docs/09-api-contract.md "Service account") — registered alongside, never instead
// of, the cookie schemes above; endpoints opt in to accepting it via
// RequireContentAccess (ContentAccessEndpointExtensions), never as the default.
authenticationBuilder.AddScheme<Microsoft.AspNetCore.Authentication.AuthenticationSchemeOptions, ServiceTokenAuthenticationHandler>(
    ServiceTokenAuthenticationDefaults.Scheme, _ => { });

// Validate the security stamp on every request (not only every N minutes) so disabling
// a user or resetting their password invalidates existing sessions immediately.
builder.Services.Configure<SecurityStampValidatorOptions>(options =>
{
    options.ValidationInterval = TimeSpan.Zero;
});

// --- Authorization -------------------------------------------------------------------
builder.Services.AddScoped<Microsoft.AspNetCore.Authorization.IAuthorizationHandler, WorkspaceRoleAuthorizationHandler>();
builder.Services.AddScoped<Microsoft.AspNetCore.Authorization.IAuthorizationHandler, ContentAccessAuthorizationHandler>();
builder.Services.AddAuthorizationBuilder()
    .AddPolicy(AuthorizationPolicies.RequireReader, policy =>
        policy.Requirements.Add(new WorkspaceRoleRequirement(WorkspaceRole.Reader)))
    .AddPolicy(AuthorizationPolicies.RequireEditor, policy =>
        policy.Requirements.Add(new WorkspaceRoleRequirement(WorkspaceRole.Editor)))
    .AddPolicy(AuthorizationPolicies.RequireAdministrator, policy =>
        policy.Requirements.Add(new WorkspaceRoleRequirement(WorkspaceRole.Administrator)))
    .AddPolicy(AuthorizationPolicies.IngestionWrite, policy =>
    {
        policy.AddAuthenticationSchemes(
            IdentityConstants.ApplicationScheme,
            ServiceTokenAuthenticationDefaults.Scheme);
        policy.RequireAuthenticatedUser();
        policy.Requirements.Add(new ContentAccessRequirement(WorkspaceRole.Editor, Scopes.IngestionWrite));
    })
    .AddPolicy(AuthorizationPolicies.IngestionReview, policy =>
    {
        // Authenticate both supported schemes so a valid service token is denied with
        // 403 rather than being mistaken for an anonymous caller. Review itself is
        // still reserved for a human cookie session, including when a principal ever
        // contains claims from multiple identities.
        policy.AddAuthenticationSchemes(
            IdentityConstants.ApplicationScheme,
            ServiceTokenAuthenticationDefaults.Scheme);
        policy.RequireAuthenticatedUser();
        policy.RequireAssertion(context => !context.User.HasClaim(
            claim => claim.Type == ServiceTokenAuthenticationHandler.ServiceAccountClaimType));
        policy.Requirements.Add(new WorkspaceRoleRequirement(WorkspaceRole.Editor));
    });

// --- Anti-forgery (CSRF) ---------------------------------------------------------------
builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = "X-CSRF-Token";
    options.Cookie.Name = "ikh_csrf";
    // Must be readable by the SPA so it can echo the value back in the header; the
    // value is not a session credential by itself (double-submit pattern).
    options.Cookie.HttpOnly = false;
    options.Cookie.SameSite = SameSiteMode.Strict;
    options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
});

// --- Rate limiting ---------------------------------------------------------------------
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

    options.AddPolicy(RateLimitPolicies.Login, context =>
        CreateRemoteIpPartition(context, permitLimit: 10));
    options.AddPolicy(RateLimitPolicies.ExternalLogin, context =>
        CreateRemoteIpPartition(context, permitLimit: 30));
    options.AddPolicy(RateLimitPolicies.Setup, context =>
        CreateRemoteIpPartition(context, permitLimit: 5));
    options.AddPolicy(RateLimitPolicies.Recovery, context =>
        CreateRemoteIpPartition(context, permitLimit: 10));
    options.AddPolicy(RateLimitPolicies.SourceUpload, context =>
        CreateRemoteIpPartition(context, permitLimit: 5));
    options.AddPolicy(RateLimitPolicies.Search, context =>
        CreateRemoteIpPartition(context, permitLimit: 60));
    options.AddPolicy(RateLimitPolicies.JobCreation, context =>
        CreateRemoteIpPartition(context, permitLimit: 10));
    // Personal navigation writes happen on ordinary page views; bound them without
    // getting in the way of fast reading.
    options.AddPolicy(RateLimitPolicies.Curation, context =>
        CreateRemoteIpPartition(context, permitLimit: 60));
    options.AddPolicy(RateLimitPolicies.PersonalNavigation, context =>
        CreateRemoteIpPartition(context, permitLimit: 240));
});

// --- Use cases (composition root) -------------------------------------------------------
builder.Services.AddScoped<CompleteFirstRunSetupUseCase>();
builder.Services.AddScoped<LoginUseCase>();
builder.Services.AddScoped<LogoutUseCase>();
builder.Services.AddScoped<CompleteExternalSignInUseCase>();
builder.Services.AddScoped<LinkExternalLoginUseCase>();
builder.Services.AddScoped<UnlinkExternalLoginUseCase>();
builder.Services.AddScoped<GetSessionUseCase>();
builder.Services.AddScoped<IssueRecoveryTokenUseCase>();
builder.Services.AddScoped<RedeemRecoveryTokenUseCase>();
builder.Services.AddScoped<CreateWorkspaceUserUseCase>();
builder.Services.AddScoped<ListWorkspaceUsersUseCase>();
builder.Services.AddScoped<UpdateWorkspaceUserUseCase>();
builder.Services.AddScoped<SearchWorkspaceMembersUseCase>();

builder.Services.AddScoped<CreatePageUseCase>();
builder.Services.AddScoped<BeginPageCreationSessionUseCase>();
builder.Services.AddScoped<CommitPageCreationSessionUseCase>();
builder.Services.AddScoped<DiscardPageCreationSessionUseCase>();
builder.Services.AddScoped<CleanupExpiredPageCreationSessionsUseCase>();
builder.Services.AddHostedService<ItWorx.KnowledgeHub.Api.BackgroundServices.StagingSessionCleanupBackgroundService>();
builder.Services.AddHostedService<ItWorx.KnowledgeHub.Api.BackgroundServices.OperationalTelemetryBackgroundService>();
builder.Services.AddHostedService<ItWorx.KnowledgeHub.Api.BackgroundServices.JobWorker>();
builder.Services.AddHostedService<ItWorx.KnowledgeHub.Api.BackgroundServices.BackupScheduleWorker>();
builder.Services.AddScoped<GetPageUseCase>();
builder.Services.AddScoped<GetPageChildrenUseCase>();
builder.Services.AddScoped<UpdatePageUseCase>();
builder.Services.AddScoped<MovePageUseCase>();
builder.Services.AddScoped<TrashPageUseCase>();
builder.Services.AddScoped<RestorePageUseCase>();
builder.Services.AddScoped<SaveDraftUseCase>();
builder.Services.AddScoped<GetDraftUseCase>();
builder.Services.AddScoped<DiscardDraftUseCase>();
builder.Services.AddScoped<ReviewPageUseCase>();
builder.Services.AddScoped<PreviewTagOperationUseCase>();
builder.Services.AddScoped<ApplyTagOperationUseCase>();
builder.Services.AddScoped<UndoTagOperationUseCase>();
builder.Services.AddScoped<PreviewBranchOperationUseCase>();
builder.Services.AddScoped<ApplyBranchOperationUseCase>();
builder.Services.AddScoped<UndoBranchOperationUseCase>();
builder.Services.AddSingleton(services => services.GetRequiredService<IConfiguration>().GetSection(GitDocumentSyncOptions.SectionName).Get<GitDocumentSyncOptions>() ?? new GitDocumentSyncOptions());
builder.Services.AddScoped<ItWorx.KnowledgeHub.Application.Sources.UseCases.SyncGitDocumentSourceUseCase>();
builder.Services.AddScoped<ItWorx.KnowledgeHub.Application.Sources.UseCases.GitDocumentSourceAdministration>();
builder.Services.AddScoped<ItWorx.KnowledgeHub.Application.Sources.UseCases.GitDocumentSyncScheduler>();
builder.Services.AddHostedService<ItWorx.KnowledgeHub.Api.BackgroundServices.GitDocumentSyncWorker>();
builder.Services.AddScoped<GetFavoritesUseCase>();
builder.Services.AddScoped<AddFavoriteUseCase>();
builder.Services.AddScoped<RemoveFavoriteUseCase>();
builder.Services.AddScoped<RecordPageVisitUseCase>();
builder.Services.AddScoped<GetRecentPagesUseCase>();
builder.Services.AddScoped<GetPageRevisionsUseCase>();
builder.Services.AddScoped<GetPageRevisionUseCase>();
builder.Services.AddScoped<RestorePageRevisionUseCase>();
builder.Services.AddScoped<GetPageBacklinksUseCase>();
builder.Services.AddScoped<SearchPagesUseCase>();
builder.Services.AddScoped<GetRagPublicationManifestUseCase>();
builder.Services.AddScoped<PurgeTrashUseCase>();

builder.Services.AddScoped<UploadAttachmentUseCase>();
builder.Services.AddScoped<GetAttachmentContentUseCase>();
builder.Services.AddScoped<GetPageAttachmentsUseCase>();

builder.Services.AddScoped<CreateIngestionProposalUseCase>();
builder.Services.AddScoped<SubmitManualIngestionProposalUseCase>();
builder.Services.AddScoped<PatchIngestionProposalUseCase>();
builder.Services.AddScoped<ApplyIngestionProposalAnalysisUseCase>();
builder.Services.AddScoped<DecideIngestionProposalUseCase>();
builder.Services.AddScoped<RetryIngestionProposalUseCase>();
builder.Services.AddScoped<StageIngestionProposalSourceUseCase>();
builder.Services.AddScoped<PublishIngestionProposalUseCase>();
builder.Services.AddScoped<CleanupExpiredIngestionSourcesUseCase>();

builder.Services.AddScoped<PreflightImportUseCase>();
builder.Services.AddScoped<ExecuteImportUseCase>();
builder.Services.AddScoped<RollbackImportUseCase>();
builder.Services.AddScoped<GetImportJobUseCase>();
builder.Services.AddScoped<PurgeSourceBatchUseCase>();

builder.Services.AddScoped<CreateProjectUseCase>();
builder.Services.AddScoped<UpdateProjectUseCase>();
builder.Services.AddScoped<ChangeProjectStatusUseCase>();
builder.Services.AddScoped<GetProjectOverviewUseCase>();
builder.Services.AddScoped<ListProjectsUseCase>();
builder.Services.AddScoped<GetProjectCatalogTotalsUseCase>();
builder.Services.AddScoped<SetProjectIconUseCase>();
builder.Services.AddScoped<LinkProjectDocumentUseCase>();
builder.Services.AddScoped<UnlinkProjectDocumentUseCase>();
builder.Services.AddScoped<CreateProjectUpdateUseCase>();
builder.Services.AddScoped<GetProjectUpdatesUseCase>();
builder.Services.AddScoped<CreateProjectMilestoneUseCase>();
builder.Services.AddScoped<UpdateProjectMilestoneUseCase>();
builder.Services.AddScoped<GetProjectMilestonesUseCase>();
builder.Services.AddScoped<GetProjectContextUseCase>();

builder.Services.AddScoped<CreateDecisionUseCase>();
builder.Services.AddScoped<AcceptDecisionUseCase>();
builder.Services.AddScoped<RejectDecisionUseCase>();
builder.Services.AddScoped<WithdrawDecisionUseCase>();
builder.Services.AddScoped<GetDecisionUseCase>();
builder.Services.AddScoped<ListDecisionsUseCase>();

builder.Services.AddScoped<CreateRunbookUseCase>();
builder.Services.AddScoped<GetRunbookUseCase>();
builder.Services.AddScoped<ListRunbooksUseCase>();
builder.Services.AddScoped<ValidateRunbookUseCase>();
builder.Services.AddScoped<UpdateRunbookProfileUseCase>();

builder.Services.AddScoped<CreateServiceAccountUseCase>();
builder.Services.AddScoped<IssueServiceAccountTokenUseCase>();
builder.Services.AddScoped<RevokeServiceAccountTokenUseCase>();
builder.Services.AddScoped<ListServiceAccountsUseCase>();
builder.Services.AddScoped<AuthenticateServiceTokenUseCase>();
builder.Services.AddSingleton<ServiceTokenFailureRateLimiter>();

builder.Services.AddScoped<CreateBackupUseCase>();
builder.Services.AddScoped<ListBackupsUseCase>();

builder.Services.AddScoped<GetInfrastructureOverviewUseCase>();
builder.Services.AddScoped<ListInfrastructureServicesUseCase>();
builder.Services.AddScoped<ListInfrastructureServiceSummariesUseCase>();
builder.Services.AddScoped<ListInfrastructureVolumesUseCase>();
builder.Services.AddScoped<GetInfrastructureServiceUseCase>();
builder.Services.AddScoped<ListInfrastructureChangesUseCase>();
builder.Services.AddScoped<SynchronizeInfrastructureInventoryUseCase>();
builder.Services.AddScoped<UnifiedSearchUseCase>();
builder.Services.AddScoped<ItWorx.KnowledgeHub.Application.Infrastructure.Validation.EditorialProfileValidator>();
builder.Services.AddScoped<UpdateInfrastructureEditorialProfileUseCase>();
builder.Services.AddScoped<SetManualOverrideUseCase>();
builder.Services.AddScoped<RemoveManualOverrideUseCase>();
builder.Services.AddScoped<ReviewInfrastructureServiceUseCase>();
builder.Services.AddScoped<ImportCuratedInventoryPackageUseCase>();

// --- Forwarded headers (reverse proxy) ---------------------------------------------------
// Deliberately a single semicolon-delimited string, matching the existing AllowedHosts
// convention in this same configuration surface, rather than a bound string[] array — a
// single KnowledgeHub__TrustedProxies environment variable is far easier to wire through
// Docker Compose than N indexed KnowledgeHub__TrustedProxies__0/__1/... entries, and no
// production topology needs more than a couple of entries (docs/23-deployment-unraid.md
// "Reverse proxy"). Left unset, this defaults to empty and no forwarded header is ever
// honored — see EVIDENCE.md "Production configuration" (item 22).
//
// Resolved via AddOptions<T>().Configure<IConfiguration>(...) — a lazy DI factory
// evaluated at options-resolution time — rather than reading builder.Configuration[...]
// eagerly into a captured local here. A prior milestone hit the exact same class of bug
// for DatabaseConnectionOptions (docs/adr/ADR-016-m7-operations-backup-and-unraid.md;
// EVIDENCE.md "M7 — real defects"): WebApplicationFactory-based test configuration
// overrides only attach to IConfiguration once the host is actually built, which happens
// *after* top-level Program.cs statements like a plain eager read already ran — so an
// eager read here would silently keep using the pre-override (empty) value in every
// ForwardedHeadersTrustTests case, exactly like that prior bug did.
builder.Services.AddOptions<Microsoft.AspNetCore.Builder.ForwardedHeadersOptions>()
    .Configure<Microsoft.Extensions.Configuration.IConfiguration>((options, configuration) =>
    {
        var trustedProxies = (configuration["KnowledgeHub:TrustedProxies"] ?? string.Empty)
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(entry => System.Net.IPAddress.TryParse(entry, out var address) ? address : null)
            .Where(address => address is not null)
            .Select(address => address!)
            .ToArray();

        // ASP.NET Core's ForwardedHeadersMiddleware only enforces its KnownProxies/
        // KnownIPNetworks allow-list when that list is non-empty ("checkKnownIps"); an
        // *empty* list does not mean "trust nobody", it means "skip the IP check entirely
        // and trust every caller" — the opposite of what clearing the built-in
        // loopback-only default looks like it should do. Found by a real integration test
        // (ForwardedHeadersTrustTests) asserting the untrusted case, not by inspection: an
        // unconfigured deployment (every deployment before today, since this environment
        // variable did not previously exist) was silently honoring a self-reported
        // X-Forwarded-For/X-Forwarded-Proto from *any* direct caller — letting a client
        // spoof its own audited/rate-limited IP with no reverse proxy involved at all.
        // Fixed by disabling the middleware outright (ForwardedHeaders.None) whenever no
        // trusted proxy is configured, instead of relying on an empty allow-list.
        options.ForwardedHeaders = trustedProxies.Length > 0
            ? Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedFor
                | Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedProto
            : Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.None;
        options.KnownIPNetworks.Clear();
        options.KnownProxies.Clear();

        foreach (var address in trustedProxies)
        {
            options.KnownProxies.Add(address);
        }
    });

var app = builder.Build();

// Maintenance-mode restore invocation of the same deployable image — never reachable
// through the normal HTTP pipeline (docs/18-backup-restore.md; ADR-016 decision 4).
// Exits immediately, before any web host, migration or bootstrap logic runs.
if (RestoreModeRunner.IsRestoreMode(args))
{
    var restoreExitCode = await RestoreModeRunner.RunAsync(args, app.Services, Console.Out, CancellationToken.None);
    Environment.Exit(restoreExitCode);
}

// A second maintenance-mode invocation: apply only the schema-drift guard and
// pending migrations against a restore target, deliberately WITHOUT the ordinary
// startup's installation-row side effect below. docs/18-backup-restore.md
// step 6 is "Start the recorded/current compatible application in maintenance mode"
// specifically so the target is migrated but otherwise untouched before restore's own
// "clean target" check runs — a normal startup lazily creates the singleton
// installation row as a side effect of IInstallationRepository.IsSetupCompleteAsync,
// which would then make every restore rehearsal fail that check. Found via an actual
// restore rehearsal against a real freshly-migrated target, not by inspection.
if (args.Contains("--migrate-only", StringComparer.Ordinal))
{
    using (var migrateScope = app.Services.CreateScope())
    {
        var migrateDb = migrateScope.ServiceProvider.GetRequiredService<KnowledgeHubDbContext>();
        await SchemaGuard.EnsureCompatibleAsync(migrateDb.Database, CancellationToken.None);
        await migrateDb.Database.MigrateAsync();
    }

    Console.Out.WriteLine("Migraties toegepast.");
    Environment.Exit(0);
}

if (!app.Environment.IsEnvironment("Test"))
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<KnowledgeHubDbContext>();

    // M7-A02: refuse to start against a database whose applied migration history is
    // ahead of what this build knows about, before ever attempting MigrateAsync.
    await SchemaGuard.EnsureCompatibleAsync(db.Database, CancellationToken.None);
    await db.Database.MigrateAsync();


}

if (app.Environment.IsEnvironment("Test") || app.Environment.IsEnvironment("IntegrationTest"))
{
    // TestServer never simulates a real socket, so Connection.RemoteIpAddress is null
    // unless something sets it. This lets integration tests provide a deterministic
    // source address for trusted-proxy and client-scoped rate-limit checks. It is only
    // enabled in test environments.
    app.Use(async (context, next) =>
    {
        if (context.Request.Headers.TryGetValue("X-Test-Remote-Ip", out var testIp)
            && System.Net.IPAddress.TryParse(testIp.ToString(), out var parsedIp))
        {
            context.Connection.RemoteIpAddress = parsedIp;
        }

        await next();
    });
}

app.UseForwardedHeaders();
app.UseExceptionHandler();
app.UseMiddleware<CorrelationIdMiddleware>();
app.UseMiddleware<RequestTimingMiddleware>();
app.UseMiddleware<SecurityHeadersMiddleware>();

app.UseDefaultFiles();
app.UseMiddleware<PrecompressedAssetMiddleware>();
app.UseStaticFiles(StaticAssetDelivery.FileOptions());

app.UseRateLimiter();

// Must run before model binding ever reads the request body, so IdempotencyEndpointFilter
// (which re-reads the body after argument binding has already happened) can seek back to
// the start — EnableBuffering only makes the *first* read seekable if called before that
// first read occurs. Guarded to requests that actually carry the header, so ordinary
// requests are never buffered into memory unnecessarily.
app.Use(async (context, next) =>
{
    if (context.Request.Headers.ContainsKey("Idempotency-Key"))
    {
        context.Request.EnableBuffering();
    }

    await next();
});

app.UseAuthentication();
app.UseAuthorization();

app.MapGet(
    "/health/live",
    () => Results.Ok(new
    {
        status = "healthy",
        product = "ItWorx Knowledge Hub"
    }));

// Deliberately no custom ResponseWriter: the default health check middleware writes
// only the plain-text overall status ("Healthy"/"Unhealthy"), never individual check
// descriptions or exception detail (docs/19-observability.md "/health/ready": "Return
// minimal public details. Detailed diagnostics require administrator
// authentication.") — see the admin-only /api/v1/system/info below for the
// authenticated diagnostic surface.
// Readiness follows only the Knowledge Hub's required local dependencies. Trusted
// intake is optional, and its separate MCP deployment must not make ordinary page
// operations unready when unavailable.
app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = check => check.Name is "database" or "storage"
});

// Permissioned information (docs/19-observability.md "/api/v1/system/info") — unlike
// /health/live and /health/ready (which must stay anonymous so an orchestrator can
// probe them), this reports product/schema/version detail and therefore requires
// administrator authentication (docs/23-deployment-unraid.md "Operational checks"
// separately lists "authenticated system info" from the two health endpoints).
app.MapGet(
    "/api/v1/system/info",
    async (
        IHostEnvironment environment,
        IConfiguration configuration,
        IPlatformSettingsReader platformSettings,
        ReleaseManifestReader releaseManifestReader,
        KnowledgeHubDbContext db,
        CancellationToken cancellationToken) =>
    {
        var assembly = Assembly.GetExecutingAssembly();
        var version = assembly.GetName().Version?.ToString() ?? "0.0.0";
        var commit = configuration["Build:Commit"] ?? "development";
        var settings = (await platformSettings.GetEffectiveAsync(cancellationToken)).Values;
        var locale = settings.PrimaryLocale;
        var timeZone = settings.TimeZone;

        var uptimeSeconds = Math.Max(
            0,
            (long)(timeProvider.GetUtcNow() - startedAt).TotalSeconds);

        // The database migration range is the one release-identity field only the
        // *running instance itself* can know (it depends on which database it is
        // actually talking to, not on how the image was built) — computed live,
        // never baked into the static build-time manifest
        // (docs/adr/ADR-029-v2-r5-final-hardening.md).
        string? migrationRange = null;
        try
        {
            var applied = (await db.Database.GetAppliedMigrationsAsync(cancellationToken)).ToList();
            if (applied.Count > 0)
            {
                migrationRange = applied.Count == 1 ? applied[0] : $"{applied[0]}..{applied[^1]}";
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Never let a migration-history query failure break the whole endpoint —
            // the rest of the release identity is still worth returning.
        }

        var manifest = releaseManifestReader.Read();
        var release = new ReleaseIdentity(
            manifest?.SemanticVersion,
            manifest?.ReleaseTag,
            manifest?.SourceCommit ?? (commit == "development" ? null : commit),
            manifest?.ImageRepository,
            manifest?.ImageTag,
            manifest?.ImageId,
            manifest?.ImageDigest,
            manifest?.BuildTimestamp,
            manifest?.DeploymentTimestamp,
            manifest?.OpenApiVersion,
            manifest?.OpenApiHash,
            manifest?.FrontendBuildHash,
            migrationRange,
            manifest?.InventorySnapshotId,
            manifest?.BackupId);

        return Results.Ok(
            new SystemInfoResponse(
                settings.DisplayName,
                manifest?.SemanticVersion ?? version,
                commit,
                migrationRange?.Split("..").Last() ?? "Unknown",
                environment.EnvironmentName,
                locale,
                timeZone,
                uptimeSeconds,
                release));
    })
    .RequireAuthorization(AuthorizationPolicies.RequireAdministrator);

app.MapSetupEndpoints();
app.MapAuthEndpoints();
app.MapExternalLoginEndpoints();
app.MapKnowledgeCurationEndpoints();
app.MapBranchOperationEndpoints();
app.MapGitDocumentSourcesEndpoints();
app.MapAdminEndpoints();
app.MapPagesEndpoints();
app.MapDraftsEndpoints();
app.MapTemplatesEndpoints();
app.MapSearchEndpoints();
app.MapUnifiedSearchEndpoints();
app.MapRagPublicationEndpoints();
app.MapAttachmentsEndpoints();
app.MapIngestionProposalsEndpoints();
app.MapImportsEndpoints();
app.MapSourceBatchPurgeEndpoints();
app.MapProjectsEndpoints();
app.MapDecisionsEndpoints();
app.MapRunbooksEndpoints();
app.MapServiceAccountsEndpoints();
app.MapBackupsEndpoints();
app.MapAdminAuditEndpoints();
app.MapDataSourcesEndpoints();
app.MapPlatformEndpoints();
app.MapPersonalKnowledgeEndpoints();
app.MapJobsEndpoints();
app.MapInfrastructureEndpoints();
app.MapActivityEndpoints();
app.MapWorkspaceEndpoints();

// Unknown API paths answer as an API (RFC 7807 404), never with the SPA page: an API
// client must not mistake a typo or a removed route for a 200 success. Fallbacks run
// only when no other endpoint matches, so every mapped route keeps its own answer.
app.MapFallback("/api", ApiNotFound);
app.MapFallback("/api/{**path}", ApiNotFound);
// The SPA fallback uses {*path:nonfile}, so a missing hashed asset (an old page asking
// for a file a newer release replaced) stays a plain 404 rather than the SPA page.
app.MapFallbackToFile("index.html", StaticAssetDelivery.FallbackOptions());

static IResult ApiNotFound() =>
    TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, type: ItWorx.KnowledgeHub.Contracts.Errors.ProblemTypes.NotFound, title: "Deze API-route bestaat niet.");

app.Run();

static RateLimitPartition<string> CreateRemoteIpPartition(HttpContext context, int permitLimit)
{
    // Use the effective remote IP after UseForwardedHeaders has applied only headers
    // from configured trusted proxies. Never read X-Forwarded-For directly here.
    var partitionKey = context.Connection.RemoteIpAddress?.MapToIPv6().ToString() ?? "unknown";

    return RateLimitPartition.GetFixedWindowLimiter(
        partitionKey,
        _ => new FixedWindowRateLimiterOptions
        {
            AutoReplenishment = true,
            PermitLimit = permitLimit,
            QueueLimit = 0,
            Window = TimeSpan.FromMinutes(1)
        });
}

public partial class Program
{
}
