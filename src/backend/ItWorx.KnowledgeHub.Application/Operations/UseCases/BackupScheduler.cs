using System.Globalization;
using ItWorx.KnowledgeHub.Application.Identity;
using ItWorx.KnowledgeHub.Application.Jobs;
using ItWorx.KnowledgeHub.Application.Jobs.UseCases;
using ItWorx.KnowledgeHub.Domain.Identity;
using ItWorx.KnowledgeHub.Domain.Jobs;

namespace ItWorx.KnowledgeHub.Application.Operations.UseCases;

/// <summary>Internal backup planning (M10 L11). Off unless explicitly enabled.</summary>
public sealed class BackupScheduleOptions
{
    public const string SectionName = "KnowledgeHub:BackupSchedule";

    public bool Enabled { get; set; }

    /// <summary>Hours between scheduled backups, 1–168.</summary>
    public int IntervalHours { get; set; } = 24;

    /// <summary>The administrator account scheduled backups are attributed to. Planning
    /// stops as soon as this account is disabled or is no longer an administrator.</summary>
    public Guid? ActorUserId { get; set; }

    public int PollSeconds { get; set; } = 60;

    public void Validate()
    {
        IntervalHours = Math.Clamp(IntervalHours, 1, 168);
        PollSeconds = Math.Clamp(PollSeconds, 10, 3600);
    }
}

public enum BackupScheduleState
{
    Disabled,
    MissingActor,
    ActorNotAdministrator,
    JobsDisabled,
    NoWorkspace,
    Active
}

public sealed record BackupScheduleEvaluation(
    BackupScheduleState State,
    string Message,
    Guid? WorkspaceId,
    Guid? ActorId,
    int IntervalHours,
    DateTimeOffset? CurrentSlotStart,
    string? CurrentSlotKey);

public enum ScheduledBackupOutcome
{
    NotActive,
    Created,
    AlreadyScheduled,
    QueueFull,
    Rejected
}

public sealed record ScheduledBackupResult(ScheduledBackupOutcome Outcome, BackupScheduleState State, Guid? JobId);

/// <summary>
/// Decides whether the internal backup planner may run and queues at most one backup
/// job per interval. The interval slot's idempotency key is durable in PostgreSQL (the
/// unique workspace/actor/key index), so repeated polls, restarts and concurrent
/// planner instances can never create a second job for the same interval. Reading the
/// status never queues anything.
/// </summary>
public sealed class BackupScheduler(
    BackupScheduleOptions options,
    BackgroundJobsOptions jobOptions,
    IWorkspaceRepository workspaces,
    IWorkspaceMembershipRepository memberships,
    IUserAccountManager userAccounts,
    QueueBackgroundJobUseCase queue)
{
    public static DateTimeOffset SlotStart(DateTimeOffset now, int intervalHours)
    {
        var interval = TimeSpan.FromHours(intervalHours).Ticks;
        var utcTicks = now.UtcTicks;
        return new DateTimeOffset(utcTicks - (utcTicks % interval), TimeSpan.Zero);
    }

    public static string SlotKey(DateTimeOffset slotStart, int intervalHours) =>
        string.Create(CultureInfo.InvariantCulture, $"backup-schedule:{intervalHours}h:{slotStart:yyyyMMdd'T'HHmm'Z'}");

    public async Task<BackupScheduleEvaluation> EvaluateAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var interval = options.IntervalHours;
        if (!options.Enabled)
        {
            return new(BackupScheduleState.Disabled, "De interne back-upplanning staat uit; back-ups worden extern of handmatig gestart.",
                null, null, interval, null, null);
        }

        if (!jobOptions.Enabled)
        {
            return new(BackupScheduleState.JobsDisabled, "De achtergrondtaken staan uit, dus geplande back-ups kunnen niet worden uitgevoerd.",
                null, options.ActorUserId, interval, null, null);
        }

        if (options.ActorUserId is not { } actorId || actorId == Guid.Empty)
        {
            return new(BackupScheduleState.MissingActor, "Er is geen beheerdersaccount ingesteld waaraan geplande back-ups worden toegeschreven.",
                null, null, interval, null, null);
        }

        var workspaceId = await workspaces.GetDefaultWorkspaceIdAsync(cancellationToken);
        if (workspaceId is null)
        {
            return new(BackupScheduleState.NoWorkspace, "Er is nog geen werkruimte.", null, actorId, interval, null, null);
        }

        var account = await userAccounts.FindByIdAsync(actorId, cancellationToken);
        var role = account is { Enabled: true }
            ? await memberships.GetRoleAsync(workspaceId.Value, actorId, cancellationToken)
            : null;
        if (role != WorkspaceRole.Administrator)
        {
            return new(BackupScheduleState.ActorNotAdministrator,
                "Het ingestelde account is geen actieve beheerder meer; de planning is gestopt.",
                workspaceId, actorId, interval, null, null);
        }

        var slot = SlotStart(now, interval);
        return new(BackupScheduleState.Active,
            string.Create(CultureInfo.InvariantCulture, $"Elke {interval} uur wordt een back-up ingepland."),
            workspaceId, actorId, interval, slot, SlotKey(slot, interval));
    }

    /// <summary>Queues the current interval's backup if the planner may run and none was
    /// queued for this interval yet.</summary>
    public async Task<ScheduledBackupResult> RunDueAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var evaluation = await EvaluateAsync(now, cancellationToken);
        if (evaluation.State != BackupScheduleState.Active)
        {
            return new(ScheduledBackupOutcome.NotActive, evaluation.State, null);
        }

        var result = await queue.QueueScheduledBackupAsync(
            evaluation.WorkspaceId!.Value, evaluation.ActorId!.Value, evaluation.CurrentSlotKey!,
            evaluation.CurrentSlotStart!.Value, evaluation.IntervalHours, cancellationToken);
        var outcome = result.Status switch
        {
            EnqueueJobStatus.Created => ScheduledBackupOutcome.Created,
            EnqueueJobStatus.Existing => ScheduledBackupOutcome.AlreadyScheduled,
            EnqueueJobStatus.QueueFull => ScheduledBackupOutcome.QueueFull,
            _ => ScheduledBackupOutcome.Rejected
        };
        return new(outcome, evaluation.State, result.Job?.Id);
    }

    /// <summary>The job queued for the current interval, if any (read-only).</summary>
    public static async Task<BackgroundJob?> FindCurrentSlotJobAsync(
        BackupScheduleEvaluation evaluation,
        IBackgroundJobRepository jobs,
        CancellationToken cancellationToken) =>
        evaluation.State == BackupScheduleState.Active
            ? await jobs.FindByIdempotencyAsync(
                evaluation.WorkspaceId!.Value, evaluation.ActorId!.Value,
                QueueBackgroundJobUseCase.HashKey(evaluation.CurrentSlotKey!), cancellationToken)
            : null;
}
