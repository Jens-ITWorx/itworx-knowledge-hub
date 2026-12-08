using ItWorx.KnowledgeHub.Domain.Knowledge;

namespace ItWorx.KnowledgeHub.Application.Knowledge.UseCases;

public sealed record BeginPageCreationSessionCommand(Guid WorkspaceId, Guid? ParentPageId, Guid ActorId);

public enum BeginPageCreationSessionStatus
{
    Success,
    ParentNotFound
}

public sealed record BeginPageCreationSessionResult(
    BeginPageCreationSessionStatus Status, Guid? SessionId, DateTimeOffset? ExpiresAt)
{
    public static BeginPageCreationSessionResult Success(Guid sessionId, DateTimeOffset expiresAt) =>
        new(BeginPageCreationSessionStatus.Success, sessionId, expiresAt);

    public static BeginPageCreationSessionResult Failure(BeginPageCreationSessionStatus status) =>
        new(status, null, null);
}

/// <summary>Step 1 of the staged page-creation flow
/// (docs/adr/ADR-025-v2-r1-data-integrity-remediation.md): opens a session an editor
/// can immediately start uploading real attachments into, before any page exists —
/// the fix for the "half-published page with broken attachment links" defect (audit
/// finding H1).</summary>
public sealed class BeginPageCreationSessionUseCase(
    IPageRepository pages, IPageCreationSessionRepository sessions, PageCreationSessionOptions options, TimeProvider timeProvider)
{
    public async Task<BeginPageCreationSessionResult> ExecuteAsync(
        BeginPageCreationSessionCommand command, CancellationToken cancellationToken)
    {
        if (command.ParentPageId is { } parentId && await pages.FindAsync(parentId, cancellationToken) is null)
        {
            return BeginPageCreationSessionResult.Failure(BeginPageCreationSessionStatus.ParentNotFound);
        }

        var now = timeProvider.GetUtcNow();
        var session = PageCreationSession.Open(command.WorkspaceId, command.ParentPageId, command.ActorId, now, options.Lifespan);
        sessions.Add(session);
        await sessions.SaveChangesAsync(cancellationToken);

        return BeginPageCreationSessionResult.Success(session.Id, session.ExpiresAt);
    }
}
