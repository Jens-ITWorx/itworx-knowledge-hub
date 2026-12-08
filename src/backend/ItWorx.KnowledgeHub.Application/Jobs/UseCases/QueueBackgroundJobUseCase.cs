using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ItWorx.KnowledgeHub.Application.Audit;
using ItWorx.KnowledgeHub.Domain.Jobs;

namespace ItWorx.KnowledgeHub.Application.Jobs.UseCases;

public sealed record QueueJobCommand(
    Guid WorkspaceId,
    Guid ActorId,
    string IdempotencyKey,
    string? CorrelationId);

public sealed record QueueCourseTaggingJobCommand(
    Guid WorkspaceId,
    Guid ActorId,
    Guid RootPageId,
    string Tag,
    string IdempotencyKey,
    string? CorrelationId);

public sealed class QueueBackgroundJobUseCase(
    IBackgroundJobRepository jobs,
    TimeProvider timeProvider,
    BackgroundJobsOptions options)
{
    private static readonly JsonSerializerOptions PayloadOptions = new(JsonSerializerDefaults.Web);

    public async Task<EnqueueJobResult> QueueCourseTaggingAsync(
        QueueCourseTaggingJobCommand command,
        CancellationToken cancellationToken)
    {
        var tag = NormalizeTag(command.Tag);
        if (command.RootPageId == Guid.Empty || tag is null || !TryValidateKey(command.IdempotencyKey))
            throw new ArgumentException("Ongeldige cursustagtaak.");

        var payload = JsonSerializer.Serialize(new { rootPageId = command.RootPageId, tag }, PayloadOptions);
        var job = Create(
            command.WorkspaceId, command.ActorId, BackgroundJobType.CourseTagging, payload,
            command.IdempotencyKey, command.CorrelationId, total: 0);
        return await EnqueueAsync(job, command.RootPageId, tag, cancellationToken);
    }

    public async Task<EnqueueJobResult> QueueBackupAsync(QueueJobCommand command, CancellationToken cancellationToken)
    {
        if (!TryValidateKey(command.IdempotencyKey))
            throw new ArgumentException("Een geldige Idempotency-Key is verplicht.");

        var payload = "{}";
        var job = Create(
            command.WorkspaceId, command.ActorId, BackgroundJobType.Backup, payload,
            command.IdempotencyKey, command.CorrelationId, total: 1);
        return await EnqueueAsync(job, null, null, cancellationToken);
    }

    /// <summary>Queues the backup for one planner interval (M10 L11). The key is the
    /// interval slot, so the durable unique index allows exactly one job per interval.
    /// Recorded as a system action on behalf of the configured administrator.</summary>
    public async Task<EnqueueJobResult> QueueScheduledBackupAsync(
        Guid workspaceId,
        Guid actorId,
        string slotKey,
        DateTimeOffset slotStart,
        int intervalHours,
        CancellationToken cancellationToken)
    {
        if (!TryValidateKey(slotKey))
            throw new ArgumentException("Ongeldige planningssleutel.");

        var payload = JsonSerializer.Serialize(new { scheduledSlot = slotStart, intervalHours }, PayloadOptions);
        var job = Create(workspaceId, actorId, BackgroundJobType.Backup, payload, slotKey, slotKey, total: 1);
        return await EnqueueAsync(job, null, null, cancellationToken, AuditActorKind.System, "scheduler",
            $"Geplande back-up voor het interval vanaf {slotStart:u} toegevoegd aan de wachtrij (elke {intervalHours} uur).");
    }

    /// <summary>Queues a sync of one Gitea document source (M13). Scheduled syncs use the
    /// interval slot as key, so the durable unique index allows one per interval.</summary>
    public async Task<EnqueueJobResult> QueueGitDocumentSyncAsync(
        Guid workspaceId,
        Guid actorId,
        Guid sourceId,
        string idempotencyKey,
        string? correlationId,
        bool scheduled,
        CancellationToken cancellationToken)
    {
        if (sourceId == Guid.Empty || !TryValidateKey(idempotencyKey))
            throw new ArgumentException("Ongeldige Gitea-synchronisatietaak.");

        var payload = JsonSerializer.Serialize(new { sourceId, scheduled }, PayloadOptions);
        var job = Create(workspaceId, actorId, BackgroundJobType.GitDocumentSync, payload, idempotencyKey, correlationId, total: 1);
        return scheduled
            ? await EnqueueAsync(job, null, null, cancellationToken, AuditActorKind.System, "scheduler", "Geplande Gitea-synchronisatie toegevoegd aan de wachtrij.")
            : await EnqueueAsync(job, null, null, cancellationToken);
    }

    public static string HashKey(string idempotencyKey) => Hash(idempotencyKey.Trim());

    private Task<EnqueueJobResult> EnqueueAsync(
        BackgroundJob job,
        Guid? rootPageId,
        string? tag,
        CancellationToken cancellationToken,
        AuditActorKind actorKind = AuditActorKind.User,
        string source = "web",
        string? summary = null) =>
        jobs.EnqueueAsync(
            job, rootPageId, tag, options.MaxCoursePages,
            new BackgroundJobQueueLimits(options.MaxPendingPerWorkspace, options.MaxPendingPerActor, options.MaxCreatedPerDay),
            new AuditEventRecord(
                actorKind,
                job.ActorId,
                Source: source,
                Action: "job.queued",
                TargetType: "background_job",
                TargetId: job.Id.ToString("D"),
                Summary: summary ?? $"Achtergrondtaak '{job.Type}' toegevoegd aan de wachtrij.",
                job.CorrelationId,
                job.CreatedAt),
            cancellationToken);

    private BackgroundJob Create(
        Guid workspaceId,
        Guid actorId,
        BackgroundJobType type,
        string payload,
        string idempotencyKey,
        string? correlationId,
        int total)
    {
        var now = timeProvider.GetUtcNow();
        var keyHash = Hash(idempotencyKey.Trim());
        var payloadHash = Hash($"{type}:{payload}");
        return BackgroundJob.Create(
            Guid.NewGuid(), workspaceId, actorId, type, payload, keyHash, payloadHash,
            correlationId, now, total);
    }

    private static string? NormalizeTag(string? raw)
    {
        var tag = raw?.Trim();
        if (string.IsNullOrEmpty(tag) || tag.Length > 64 || tag.Any(char.IsControl))
            return null;
        return tag.ToLowerInvariant();
    }

    private static bool TryValidateKey(string? key) =>
        !string.IsNullOrWhiteSpace(key)
        && key.Length <= 128
        && key.Trim().Length > 0
        && !key.Any(char.IsControl);

    private static string Hash(string value) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
}

public sealed class BackgroundJobsOptions
{
    public const string SectionName = "KnowledgeHub:Jobs";
    public bool Enabled { get; set; } = true;
    public int MaxCoursePages { get; set; } = 100_000;
    public int MaxPendingPerWorkspace { get; set; } = 10;
    public int MaxPendingPerActor { get; set; } = 3;
    public int MaxCreatedPerDay { get; set; } = 100;
    public int MaxConcurrency { get; set; } = 2;
    public int LeaseSeconds { get; set; } = 120;
    public int LeaseRenewSeconds { get; set; } = 30;
    public int PollMilliseconds { get; set; } = 1000;
    public int SsePollMilliseconds { get; set; } = 1000;
    public int SseHeartbeatSeconds { get; set; } = 15;

    public void Validate()
    {
        MaxCoursePages = Math.Clamp(MaxCoursePages, 1, 100_000);
        MaxPendingPerWorkspace = Math.Clamp(MaxPendingPerWorkspace, 1, 100);
        MaxPendingPerActor = Math.Clamp(MaxPendingPerActor, 1, MaxPendingPerWorkspace);
        MaxCreatedPerDay = Math.Clamp(MaxCreatedPerDay, 1, 1000);
        MaxConcurrency = Math.Clamp(MaxConcurrency, 1, 8);
        LeaseSeconds = Math.Clamp(LeaseSeconds, 30, 600);
        LeaseRenewSeconds = Math.Clamp(LeaseRenewSeconds, 10, Math.Max(10, LeaseSeconds / 2));
        PollMilliseconds = Math.Clamp(PollMilliseconds, 100, 30_000);
        SsePollMilliseconds = Math.Clamp(SsePollMilliseconds, 250, 10_000);
        SseHeartbeatSeconds = Math.Clamp(SseHeartbeatSeconds, 5, 60);
    }
}
