using System.Text.Json;
using ItWorx.KnowledgeHub.Application.Audit;
using ItWorx.KnowledgeHub.Application.Automation;
using ItWorx.KnowledgeHub.Domain.Automation;
using ItWorx.KnowledgeHub.Domain.Knowledge;

namespace ItWorx.KnowledgeHub.Application.Knowledge.UseCases;

public enum BranchOperationStatus
{
    Applied,
    Invalid,
    NotFound,
    TooLarge,
    NothingToChange,
    Conflict
}

public sealed record BranchOperationCommand(
    Guid WorkspaceId,
    Guid RootPageId,
    BranchOperationKind Kind,
    DocumentStatus? TargetStatus,
    IReadOnlyList<string>? Labels,
    Guid ActorId,
    string? CorrelationId);

/// <param name="BranchPageCount">Non-trashed pages in the branch, root included.</param>
public sealed record BranchOperationOutcome(
    BranchOperationStatus Status,
    Guid? OperationId,
    int BranchPageCount,
    int AffectedPageCount,
    int SkippedPageCount,
    IReadOnlyList<string> SamplePageTitles,
    string? Error)
{
    internal static BranchOperationOutcome Fail(BranchOperationStatus status, string? error = null) =>
        new(status, null, 0, 0, 0, [], error);
}

/// <summary>Shared preparation for preview and apply: loads the branch and builds the
/// operation, or explains why it cannot run.</summary>
internal static class BranchOperationPlanner
{
    public static async Task<(BranchOperation? Operation, IReadOnlyList<Page> Branch, BranchOperationOutcome? Failure)> PlanAsync(
        IBranchOperationRepository repository, BranchOperationCommand command, bool track, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var branch = await repository.FindBranchAsync(command.WorkspaceId, command.RootPageId, BranchOperation.MaxPages, track, cancellationToken);
        if (branch is null || branch.Count == 0)
        {
            return (null, [], BranchOperationOutcome.Fail(BranchOperationStatus.NotFound));
        }

        if (branch.Count > BranchOperation.MaxPages)
        {
            return (null, [], BranchOperationOutcome.Fail(
                BranchOperationStatus.TooLarge,
                $"Deze tak heeft meer dan {BranchOperation.MaxPages} pagina's. Kies een kleinere tak."));
        }

        try
        {
            var operation = BranchOperation.Create(
                command.WorkspaceId, branch[0], command.Kind, command.TargetStatus, command.Labels, command.ActorId, now);
            return (operation, branch, null);
        }
        catch (ArgumentException exception)
        {
            return (null, [], BranchOperationOutcome.Fail(BranchOperationStatus.Invalid, exception.Message));
        }
    }

    public static IReadOnlyList<string> Sample(IEnumerable<Page> changed) =>
        changed.Select(page => page.TitleValue).Take(10).ToList();
}

/// <summary>Shows what a branch operation would change, without changing anything.</summary>
public sealed class PreviewBranchOperationUseCase(IBranchOperationRepository repository, TimeProvider timeProvider)
{
    public async Task<BranchOperationOutcome> ExecuteAsync(BranchOperationCommand command, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var (operation, branch, failure) = await BranchOperationPlanner.PlanAsync(repository, command, track: false, now, cancellationToken);
        if (failure is not null)
        {
            return failure;
        }

        // Untracked copies: applying the operation to them changes nothing in storage.
        var changed = branch.Where(page => operation!.ApplyTo(page, now)).ToList();
        return new BranchOperationOutcome(
            changed.Count == 0 ? BranchOperationStatus.NothingToChange : BranchOperationStatus.Applied,
            null, branch.Count, changed.Count, operation!.SkippedPageCount, BranchOperationPlanner.Sample(changed), null);
    }
}

/// <summary>Applies a status or label change to a page and its non-trashed descendants in
/// one transaction (ADR-047). A status change publishes a new revision per page, with an
/// outbox event, exactly like an ordinary edit.</summary>
public sealed class ApplyBranchOperationUseCase(
    IBranchOperationRepository repository,
    IOutboxRepository outbox,
    IAuditEventRecorder auditEvents,
    TimeProvider timeProvider)
{
    public async Task<BranchOperationOutcome> ExecuteAsync(BranchOperationCommand command, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var (operation, branch, failure) = await BranchOperationPlanner.PlanAsync(repository, command, track: true, now, cancellationToken);
        if (failure is not null)
        {
            return failure;
        }

        var changed = branch.Where(page => operation!.ApplyTo(page, now)).ToList();
        if (changed.Count == 0)
        {
            return new BranchOperationOutcome(BranchOperationStatus.NothingToChange, null, branch.Count, 0, operation!.SkippedPageCount, [], null);
        }

        if (operation!.Kind == BranchOperationKind.SetStatus)
        {
            var summary = $"Status gewijzigd naar {StatusLabel(operation.TargetStatus!.Value)} via takbewerking op '{operation.RootTitle}'.";
            foreach (var page in changed)
            {
                repository.AddRevision(PageRevision.FromPage(page, summary));
                outbox.Add(OutboxMessage.Create(
                    "page.updated.v1", "page", page.Id.ToString(),
                    JsonSerializer.Serialize(new { pageId = page.Id, revisionNumber = page.CurrentRevisionNumber }),
                    now));
            }
        }

        repository.Add(operation);
        auditEvents.Add(new AuditEventRecord(
            AuditActorKind.User,
            command.ActorId,
            Source: "web",
            Action: operation.Kind switch
            {
                BranchOperationKind.SetStatus => "branch.status_set",
                BranchOperationKind.AddLabels => "branch.labels_added",
                _ => "branch.labels_removed"
            },
            TargetType: "branch_operation",
            TargetId: operation.Id.ToString(),
            Summary: Describe(operation),
            command.CorrelationId,
            now));

        if (!await repository.SaveAsync(cancellationToken))
        {
            return BranchOperationOutcome.Fail(BranchOperationStatus.Conflict, "Een pagina in deze tak werd tegelijk gewijzigd. Probeer het opnieuw.");
        }

        return new BranchOperationOutcome(
            BranchOperationStatus.Applied, operation.Id, branch.Count, changed.Count, operation.SkippedPageCount, BranchOperationPlanner.Sample(changed), null);
    }

    internal static string Describe(BranchOperation operation)
    {
        var labels = string.Join(", ", operation.Labels.Select(label => $"'{label}'"));
        return operation.Kind switch
        {
            BranchOperationKind.SetStatus =>
                $"Status van {operation.AffectedPageCount} pagina's in tak '{operation.RootTitle}' gewijzigd naar {StatusLabel(operation.TargetStatus!.Value)}.",
            BranchOperationKind.AddLabels =>
                $"Label {labels} toegevoegd aan {operation.AffectedPageCount} pagina's in tak '{operation.RootTitle}'.",
            _ => $"Label {labels} verwijderd van {operation.AffectedPageCount} pagina's in tak '{operation.RootTitle}'."
        };
    }

    internal static string StatusLabel(DocumentStatus status) => status switch
    {
        DocumentStatus.Draft => "Concept",
        DocumentStatus.Active => "Actief",
        DocumentStatus.NeedsReview => "Te herzien",
        DocumentStatus.Deprecated => "Verouderd",
        DocumentStatus.Archived => "Gearchiveerd",
        _ => status.ToString()
    };
}

public enum UndoBranchOperationStatus
{
    Undone,
    NotFound,
    AlreadyUndone,
    Conflict
}

public sealed record UndoBranchOperationOutcome(UndoBranchOperationStatus Status, int RestoredPageCount, int SkippedPageCount);

/// <summary>Puts each page back as it was before an operation. Pages changed again since
/// are skipped and reported, never overwritten. A restored status is a new revision.</summary>
public sealed class UndoBranchOperationUseCase(
    IBranchOperationRepository repository,
    IOutboxRepository outbox,
    IAuditEventRecorder auditEvents,
    TimeProvider timeProvider)
{
    public async Task<UndoBranchOperationOutcome> ExecuteAsync(
        Guid workspaceId, Guid operationId, Guid actorId, string? correlationId, CancellationToken cancellationToken)
    {
        var operation = await repository.FindOperationAsync(workspaceId, operationId, cancellationToken);
        if (operation is null)
        {
            return new UndoBranchOperationOutcome(UndoBranchOperationStatus.NotFound, 0, 0);
        }

        if (operation.IsUndone)
        {
            return new UndoBranchOperationOutcome(UndoBranchOperationStatus.AlreadyUndone, 0, 0);
        }

        var now = timeProvider.GetUtcNow();
        var pages = (await repository.FindPagesAsync(workspaceId, operation.Items.Select(item => item.PageId).ToArray(), cancellationToken))
            .ToDictionary(page => page.Id);
        var restored = 0;
        var summary = $"Takbewerking op '{operation.RootTitle}' ongedaan gemaakt.";
        foreach (var item in operation.Items)
        {
            if (!pages.TryGetValue(item.PageId, out var page) || !operation.RestorePage(page, item, actorId, now))
            {
                continue;
            }

            restored++;
            if (operation.Kind == BranchOperationKind.SetStatus)
            {
                repository.AddRevision(PageRevision.FromPage(page, summary));
                outbox.Add(OutboxMessage.Create(
                    "page.updated.v1", "page", page.Id.ToString(),
                    JsonSerializer.Serialize(new { pageId = page.Id, revisionNumber = page.CurrentRevisionNumber }),
                    now));
            }
        }

        var skipped = operation.Items.Count - restored;
        operation.MarkUndone(actorId, now);
        auditEvents.Add(new AuditEventRecord(
            AuditActorKind.User,
            actorId,
            Source: "web",
            Action: "branch.operation_undone",
            TargetType: "branch_operation",
            TargetId: operation.Id.ToString(),
            Summary: $"{summary} {restored} pagina's hersteld, {skipped} overgeslagen omdat ze sindsdien gewijzigd zijn.",
            correlationId,
            now));

        return await repository.SaveAsync(cancellationToken)
            ? new UndoBranchOperationOutcome(UndoBranchOperationStatus.Undone, restored, skipped)
            : new UndoBranchOperationOutcome(UndoBranchOperationStatus.Conflict, 0, 0);
    }
}
