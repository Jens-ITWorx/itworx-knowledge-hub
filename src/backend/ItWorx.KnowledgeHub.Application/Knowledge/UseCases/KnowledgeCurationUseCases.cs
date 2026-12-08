using ItWorx.KnowledgeHub.Application.Audit;
using ItWorx.KnowledgeHub.Domain.Knowledge;

namespace ItWorx.KnowledgeHub.Application.Knowledge.UseCases;

public enum TagOperationStatus
{
    Applied,
    Invalid,
    NothingToChange,
    Conflict
}

public sealed record TagOperationCommand(
    Guid WorkspaceId,
    TagOperationKind Kind,
    IReadOnlyList<string> SourceTags,
    string? TargetTag,
    Guid ActorId,
    string? CorrelationId);

public sealed record TagOperationOutcome(
    TagOperationStatus Status,
    Guid? OperationId,
    int AffectedPageCount,
    IReadOnlyList<string> SamplePageTitles,
    string? Error);

/// <summary>Shows what a label operation would change, without changing anything.</summary>
public sealed class PreviewTagOperationUseCase(ITagCurationRepository repository, TimeProvider timeProvider)
{
    public async Task<TagOperationOutcome> ExecuteAsync(TagOperationCommand command, CancellationToken cancellationToken)
    {
        TagOperation operation;
        try
        {
            operation = TagOperation.Create(command.WorkspaceId, command.Kind, command.SourceTags, command.TargetTag, command.ActorId, timeProvider.GetUtcNow());
        }
        catch (ArgumentException exception)
        {
            return new TagOperationOutcome(TagOperationStatus.Invalid, null, 0, [], exception.Message);
        }

        // Untracked copies: applying the operation to them changes nothing in storage.
        var pages = await repository.FindPagesWithAnyTagAsync(command.WorkspaceId, operation.SourceTags.ToArray(), track: false, cancellationToken);
        var changed = pages.Where(operation.ApplyTo).Select(page => page.TitleValue).OrderBy(title => title, StringComparer.CurrentCulture).ToList();
        return new TagOperationOutcome(
            changed.Count == 0 ? TagOperationStatus.NothingToChange : TagOperationStatus.Applied,
            null, changed.Count, changed.Take(10).ToList(), null);
    }
}

/// <summary>Renames, merges or removes labels on every page of the workspace in one
/// transaction, recording each page's labels before and after (ADR-044).</summary>
public sealed class ApplyTagOperationUseCase(
    ITagCurationRepository repository,
    IAuditEventRecorder auditEvents,
    TimeProvider timeProvider)
{
    public async Task<TagOperationOutcome> ExecuteAsync(TagOperationCommand command, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        TagOperation operation;
        try
        {
            operation = TagOperation.Create(command.WorkspaceId, command.Kind, command.SourceTags, command.TargetTag, command.ActorId, now);
        }
        catch (ArgumentException exception)
        {
            return new TagOperationOutcome(TagOperationStatus.Invalid, null, 0, [], exception.Message);
        }

        var pages = await repository.FindPagesWithAnyTagAsync(command.WorkspaceId, operation.SourceTags.ToArray(), track: true, cancellationToken);
        var changed = pages.Where(operation.ApplyTo).Select(page => page.TitleValue).ToList();
        if (changed.Count == 0)
        {
            return new TagOperationOutcome(TagOperationStatus.NothingToChange, null, 0, [], null);
        }

        repository.Add(operation);
        auditEvents.Add(new AuditEventRecord(
            AuditActorKind.User,
            command.ActorId,
            Source: "web",
            Action: command.Kind == TagOperationKind.Rename ? "tags.renamed" : "tags.removed",
            TargetType: "tag_operation",
            TargetId: operation.Id.ToString(),
            Summary: Describe(operation),
            command.CorrelationId,
            now));

        if (!await repository.SaveAsync(cancellationToken))
        {
            return new TagOperationOutcome(TagOperationStatus.Conflict, null, 0, [], "Een pagina werd tegelijk gewijzigd. Probeer het opnieuw.");
        }

        return new TagOperationOutcome(TagOperationStatus.Applied, operation.Id, changed.Count, changed.Take(10).ToList(), null);
    }

    internal static string Describe(TagOperation operation)
    {
        var sources = string.Join(", ", operation.SourceTags.Select(tag => $"'{tag}'"));
        return operation.Kind == TagOperationKind.Rename
            ? $"Label {sources} vervangen door '{operation.TargetTag}' op {operation.AffectedPageCount} pagina's."
            : $"Label {sources} verwijderd van {operation.AffectedPageCount} pagina's.";
    }
}

public enum UndoTagOperationStatus
{
    Undone,
    NotFound,
    AlreadyUndone,
    Conflict
}

public sealed record UndoTagOperationOutcome(UndoTagOperationStatus Status, int RestoredPageCount, int SkippedPageCount);

/// <summary>Restores the labels each page had before an operation. Pages whose labels
/// changed again afterwards are skipped and reported, never overwritten.</summary>
public sealed class UndoTagOperationUseCase(
    ITagCurationRepository repository,
    IAuditEventRecorder auditEvents,
    TimeProvider timeProvider)
{
    public async Task<UndoTagOperationOutcome> ExecuteAsync(
        Guid workspaceId, Guid operationId, Guid actorId, string? correlationId, CancellationToken cancellationToken)
    {
        var operation = await repository.FindOperationAsync(workspaceId, operationId, cancellationToken);
        if (operation is null)
        {
            return new UndoTagOperationOutcome(UndoTagOperationStatus.NotFound, 0, 0);
        }

        if (operation.IsUndone)
        {
            return new UndoTagOperationOutcome(UndoTagOperationStatus.AlreadyUndone, 0, 0);
        }

        var pages = (await repository.FindPagesAsync(workspaceId, operation.Items.Select(item => item.PageId).ToArray(), cancellationToken))
            .ToDictionary(page => page.Id);
        var restored = 0;
        foreach (var item in operation.Items)
        {
            if (pages.TryGetValue(item.PageId, out var page) && operation.RestorePage(page, item))
            {
                restored++;
            }
        }

        var skipped = operation.Items.Count - restored;
        var now = timeProvider.GetUtcNow();
        operation.MarkUndone(actorId, now);
        auditEvents.Add(new AuditEventRecord(
            AuditActorKind.User,
            actorId,
            Source: "web",
            Action: "tags.operation_undone",
            TargetType: "tag_operation",
            TargetId: operation.Id.ToString(),
            Summary: $"Labelbewerking ongedaan gemaakt: {restored} pagina's hersteld, {skipped} overgeslagen omdat ze sindsdien gewijzigd zijn.",
            correlationId,
            now));

        return await repository.SaveAsync(cancellationToken)
            ? new UndoTagOperationOutcome(UndoTagOperationStatus.Undone, restored, skipped)
            : new UndoTagOperationOutcome(UndoTagOperationStatus.Conflict, 0, 0);
    }
}
