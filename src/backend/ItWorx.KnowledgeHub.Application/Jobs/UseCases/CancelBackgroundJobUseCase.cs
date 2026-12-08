using ItWorx.KnowledgeHub.Application.Audit;
using ItWorx.KnowledgeHub.Domain.Jobs;

namespace ItWorx.KnowledgeHub.Application.Jobs.UseCases;

public enum CancelBackgroundJobStatus
{
    NotFound,
    Requested,
    AlreadyTerminal
}

public sealed class CancelBackgroundJobUseCase(
    IBackgroundJobRepository jobs,
    TimeProvider timeProvider)
{
    public async Task<(CancelBackgroundJobStatus Status, BackgroundJob? Job)> ExecuteAsync(
        Guid workspaceId,
        Guid jobId,
        Guid actorId,
        string? correlationId,
        CancellationToken cancellationToken)
    {
        var job = await jobs.FindAsync(workspaceId, jobId, cancellationToken);
        if (job is null)
            return (CancelBackgroundJobStatus.NotFound, null);
        if (job.IsTerminal)
            return (CancelBackgroundJobStatus.AlreadyTerminal, job);

        var requestedAt = timeProvider.GetUtcNow();
        var requested = await jobs.RequestCancellationAsync(
            workspaceId,
            jobId,
            requestedAt,
            new AuditEventRecord(
                AuditActorKind.User, actorId, Source: "web", Action: "job.cancel_requested",
                TargetType: "background_job", TargetId: jobId.ToString("D"),
                Summary: "Annuleringsverzoek voor achtergrondtaak geregistreerd.",
                correlationId, requestedAt),
            cancellationToken);
        if (!requested)
        {
            job = await jobs.FindAsync(workspaceId, jobId, cancellationToken);
            if (job is null)
                return (CancelBackgroundJobStatus.NotFound, null);
            if (job.IsTerminal)
                return (CancelBackgroundJobStatus.AlreadyTerminal, job);
            return job.CancelRequestedAt is not null
                ? (CancelBackgroundJobStatus.Requested, job)
                : (CancelBackgroundJobStatus.NotFound, null);
        }
        job = await jobs.FindAsync(workspaceId, jobId, cancellationToken);
        if (job is null)
            return (CancelBackgroundJobStatus.NotFound, null);
        return (CancelBackgroundJobStatus.Requested, job);
    }
}

public sealed class BackgroundJobQueries(IBackgroundJobRepository jobs)
{
    public Task<BackgroundJob?> GetAsync(Guid workspaceId, Guid jobId, CancellationToken cancellationToken) =>
        jobs.FindAsync(workspaceId, jobId, cancellationToken);

    public Task<IReadOnlyList<BackgroundJob>> ListAsync(Guid workspaceId, int limit, CancellationToken cancellationToken) =>
        jobs.ListAsync(workspaceId, Math.Clamp(limit, 1, 100), cancellationToken);
}
