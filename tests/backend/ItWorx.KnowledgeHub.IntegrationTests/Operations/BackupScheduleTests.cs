using System.Net.Http.Json;
using ItWorx.KnowledgeHub.Application.Identity;
using ItWorx.KnowledgeHub.Application.Jobs;
using ItWorx.KnowledgeHub.Application.Jobs.UseCases;
using ItWorx.KnowledgeHub.Application.Operations.UseCases;
using ItWorx.KnowledgeHub.Contracts.Admin;
using ItWorx.KnowledgeHub.Contracts.Operations;
using ItWorx.KnowledgeHub.Domain.Jobs;
using ItWorx.KnowledgeHub.Infrastructure.Persistence;
using ItWorx.KnowledgeHub.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ItWorx.KnowledgeHub.IntegrationTests.Operations;

/// <summary>
/// M10-A07 (planner part): the internal backup planner queues at most one backup per
/// interval — durably, across repeated polls, restarts and concurrent planners — only
/// while the configured account is an active administrator, and the status endpoint
/// reports exactly what the planner can do without ever queuing anything itself.
/// The planner is driven with explicit instants, so cadence is proven without sleeps.
/// </summary>
[Collection(PostgresTestGroup.Name)]
public sealed class BackupScheduleTests(PostgresContainerFixture postgres) : OwnerSetupTestBase(
    postgres, new Dictionary<string, string?> { ["KnowledgeHub:Jobs:Enabled"] = "false" })
{
    private static readonly DateTimeOffset T0 = new(2026, 10, 22, 2, 30, 0, TimeSpan.Zero);

    private async Task<Guid> OwnerIdAsync()
    {
        using var scope = Factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<KnowledgeHubDbContext>().Users
            .Where(user => user.Email == OwnerEmail).Select(user => user.Id).SingleAsync();
    }

    private static BackupScheduler Scheduler(IServiceProvider services, Guid? actor, bool enabled = true, bool jobsEnabled = true, int intervalHours = 24) =>
        new(
            new BackupScheduleOptions { Enabled = enabled, ActorUserId = actor, IntervalHours = intervalHours },
            new BackgroundJobsOptions { Enabled = jobsEnabled },
            services.GetRequiredService<IWorkspaceRepository>(),
            services.GetRequiredService<IWorkspaceMembershipRepository>(),
            services.GetRequiredService<IUserAccountManager>(),
            services.GetRequiredService<QueueBackgroundJobUseCase>());

    private async Task<ScheduledBackupResult> RunDueAsync(Guid? actor, DateTimeOffset now, bool enabled = true, bool jobsEnabled = true)
    {
        using var scope = Factory.Services.CreateScope();
        return await Scheduler(scope.ServiceProvider, actor, enabled, jobsEnabled).RunDueAsync(now, CancellationToken.None);
    }

    private async Task<int> BackupJobCountAsync()
    {
        using var scope = Factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<KnowledgeHubDbContext>().BackgroundJobs
            .CountAsync(job => job.Type == BackgroundJobType.Backup);
    }

    [Fact]
    public async Task One_job_per_interval_across_repeated_polls_and_a_new_job_for_the_next_interval()
    {
        var owner = await OwnerIdAsync();

        var first = await RunDueAsync(owner, T0);
        var samePoll = await RunDueAsync(owner, T0.AddMinutes(1));
        var laterInInterval = await RunDueAsync(owner, T0.AddHours(21));
        var nextInterval = await RunDueAsync(owner, T0.AddHours(24));

        Assert.Equal(ScheduledBackupOutcome.Created, first.Outcome);
        Assert.Equal(ScheduledBackupOutcome.AlreadyScheduled, samePoll.Outcome);
        Assert.Equal(first.JobId, samePoll.JobId);
        Assert.Equal(ScheduledBackupOutcome.AlreadyScheduled, laterInInterval.Outcome);
        Assert.Equal(ScheduledBackupOutcome.Created, nextInterval.Outcome);
        Assert.Equal(2, await BackupJobCountAsync());

        using var scope = Factory.Services.CreateScope();
        var audit = await scope.ServiceProvider.GetRequiredService<KnowledgeHubDbContext>().AuditEvents
            .Where(item => item.Action == "job.queued" && item.Source == "scheduler").ToListAsync();
        Assert.Equal(2, audit.Count);
        Assert.All(audit, item => Assert.Equal(owner, item.ActorId));
        Assert.All(audit, item => Assert.Equal("System", item.ActorKind));
    }

    [Fact]
    public async Task Concurrent_planners_and_restarts_create_a_single_job_for_the_interval()
    {
        var owner = await OwnerIdAsync();

        // Separate scopes and scheduler instances stand in for separate processes or a
        // restarted host: only the PostgreSQL unique index coordinates them.
        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => RunDueAsync(owner, T0.AddMinutes(5))));

        Assert.Equal(1, results.Count(result => result.Outcome == ScheduledBackupOutcome.Created));
        Assert.Equal(7, results.Count(result => result.Outcome == ScheduledBackupOutcome.AlreadyScheduled));
        Assert.Single(results.Select(result => result.JobId).Distinct());
        Assert.Equal(1, await BackupJobCountAsync());
    }

    [Fact]
    public async Task Planning_stops_when_the_account_loses_administrator_rights_or_is_disabled()
    {
        using var owner = Factory.CreateClient();
        await SetupHelper.LoginAsync(owner, OwnerEmail, OwnerPassword);
        using var created = await SetupHelper.PostWithCsrfAsync(owner, "/api/v1/admin/users",
            new CreateUserRequest("Planner", "planner@itworx.test", "planner-strong-password", "Administrator"));
        var plannerId = (await created.Content.ReadFromJsonAsync<UserSummaryResponse>())!.Id;

        Assert.Equal(ScheduledBackupOutcome.Created, (await RunDueAsync(plannerId, T0)).Outcome);

        using var demote = await SetupHelper.PatchWithCsrfAsync(owner, $"/api/v1/admin/users/{plannerId}", new UpdateUserRequest("Editor", null));
        demote.EnsureSuccessStatusCode();
        var afterDemotion = await RunDueAsync(plannerId, T0.AddDays(1));

        using var promote = await SetupHelper.PatchWithCsrfAsync(owner, $"/api/v1/admin/users/{plannerId}", new UpdateUserRequest("Administrator", null));
        promote.EnsureSuccessStatusCode();
        using var disable = await SetupHelper.PatchWithCsrfAsync(owner, $"/api/v1/admin/users/{plannerId}", new UpdateUserRequest(null, false));
        disable.EnsureSuccessStatusCode();
        var afterDisable = await RunDueAsync(plannerId, T0.AddDays(2));

        Assert.Equal((ScheduledBackupOutcome.NotActive, BackupScheduleState.ActorNotAdministrator), (afterDemotion.Outcome, afterDemotion.State));
        Assert.Equal((ScheduledBackupOutcome.NotActive, BackupScheduleState.ActorNotAdministrator), (afterDisable.Outcome, afterDisable.State));
        Assert.Equal(1, await BackupJobCountAsync());
    }

    [Fact]
    public async Task Disabled_missing_actor_or_disabled_jobs_never_queue_anything()
    {
        var owner = await OwnerIdAsync();

        var disabled = await RunDueAsync(owner, T0, enabled: false);
        var missingActor = await RunDueAsync(null, T0);
        var jobsOff = await RunDueAsync(owner, T0, jobsEnabled: false);

        Assert.Equal(BackupScheduleState.Disabled, disabled.State);
        Assert.Equal(BackupScheduleState.MissingActor, missingActor.State);
        Assert.Equal(BackupScheduleState.JobsDisabled, jobsOff.State);
        Assert.All(new[] { disabled, missingActor, jobsOff }, result => Assert.Equal(ScheduledBackupOutcome.NotActive, result.Outcome));
        Assert.Equal(0, await BackupJobCountAsync());
    }

    [Fact]
    public async Task By_default_the_status_reports_an_external_schedule_and_reading_it_queues_nothing()
    {
        using var owner = Factory.CreateClient();
        await SetupHelper.LoginAsync(owner, OwnerEmail, OwnerPassword);

        BackupStatusResponse? status = null;
        for (var read = 0; read < 3; read++)
        {
            status = await owner.GetFromJsonAsync<BackupStatusResponse>("/api/v1/admin/backups/status");
        }

        Assert.Equal("Disabled", status!.SchedulerState);
        Assert.Equal("External", status.ScheduleAuthority);
        Assert.Null(status.NextScheduledRun);
        Assert.Equal(0, await BackupJobCountAsync());
    }

    [Fact]
    public async Task A_failed_backup_newer_than_the_last_success_is_reported_as_failing()
    {
        var owner = await OwnerIdAsync();
        await RunDueAsync(owner, T0);
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<KnowledgeHubDbContext>();
            // Simulates the job having exhausted its bounded retries.
            await db.Database.ExecuteSqlRawAsync(
                "UPDATE background_jobs SET status = 'Failed', completed_at = now() WHERE type = 'Backup'");
        }

        using var client = Factory.CreateClient();
        await SetupHelper.LoginAsync(client, OwnerEmail, OwnerPassword);
        var status = await client.GetFromJsonAsync<BackupStatusResponse>("/api/v1/admin/backups/status");

        Assert.Equal("Failing", status!.State);
        Assert.NotNull(status.LastFailedBackupAt);
    }
}

/// <summary>The planner enabled through configuration, with the real job worker: a
/// scheduled job really produces a verified backup, and the status shows the planner
/// as the schedule authority with a truthful next run.</summary>
[Collection(PostgresTestGroup.Name)]
public sealed class BackupScheduleWorkerTests(PostgresContainerFixture postgres) : OwnerSetupTestBase(postgres)
{
    [Fact]
    public async Task An_enabled_planner_queues_a_backup_that_the_worker_completes()
    {
        Guid ownerId;
        using (var scope = Factory.Services.CreateScope())
        {
            ownerId = await scope.ServiceProvider.GetRequiredService<KnowledgeHubDbContext>().Users
                .Where(user => user.Email == OwnerEmail).Select(user => user.Id).SingleAsync();
        }

        using var planned = Factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            services.RemoveAll<BackupScheduleOptions>();
            services.AddSingleton(new BackupScheduleOptions { Enabled = true, ActorUserId = ownerId, IntervalHours = 24, PollSeconds = 10 });
        }));
        using var client = planned.CreateClient();
        await SetupHelper.LoginAsync(client, OwnerEmail, OwnerPassword);

        var before = await client.GetFromJsonAsync<BackupStatusResponse>("/api/v1/admin/backups/status");
        Assert.Equal("Active", before!.SchedulerState);
        Assert.Equal("Application", before.ScheduleAuthority);
        Assert.NotNull(before.NextScheduledRun);

        DateTimeOffset slot;
        using (var scope = planned.Services.CreateScope())
        {
            // The hosted planner may already have queued this interval; either way there
            // is exactly one job for it.
            var now = DateTimeOffset.UtcNow;
            slot = BackupScheduler.SlotStart(now, 24);
            var outcome = (await scope.ServiceProvider.GetRequiredService<BackupScheduler>().RunDueAsync(now, CancellationToken.None)).Outcome;
            Assert.Contains(outcome, new[] { ScheduledBackupOutcome.Created, ScheduledBackupOutcome.AlreadyScheduled });
        }

        BackupStatusResponse? after = null;
        for (var attempt = 0; attempt < 120 && after?.CurrentIntervalJobStatus != "Succeeded"; attempt++)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(500));
            after = await client.GetFromJsonAsync<BackupStatusResponse>("/api/v1/admin/backups/status");
        }

        Assert.Equal("Succeeded", after!.CurrentIntervalJobStatus);
        Assert.NotNull(after.LastSuccessfulBackupAt);
        Assert.Equal("Current", after.State);
        Assert.Equal(slot.AddHours(24), after.NextScheduledRun);
    }
}

/// <summary>The compose defaults (planner off, empty actor) must bind without error.</summary>
[Collection(PostgresTestGroup.Name)]
public sealed class BackupScheduleComposeDefaultsTests(PostgresContainerFixture postgres) : OwnerSetupTestBase(
    postgres, new Dictionary<string, string?>
    {
        ["KnowledgeHub:BackupSchedule:Enabled"] = "false",
        ["KnowledgeHub:BackupSchedule:IntervalHours"] = "24",
        ["KnowledgeHub:BackupSchedule:ActorUserId"] = "",
    })
{
    [Fact]
    public async Task Empty_actor_and_disabled_planner_from_compose_defaults_start_cleanly()
    {
        var options = Factory.Services.GetRequiredService<BackupScheduleOptions>();
        Assert.False(options.Enabled);
        Assert.Null(options.ActorUserId);

        using var client = Factory.CreateClient();
        await SetupHelper.LoginAsync(client, OwnerEmail, OwnerPassword);
        var status = await client.GetFromJsonAsync<BackupStatusResponse>("/api/v1/admin/backups/status");
        Assert.Equal("Disabled", status!.SchedulerState);
    }
}
