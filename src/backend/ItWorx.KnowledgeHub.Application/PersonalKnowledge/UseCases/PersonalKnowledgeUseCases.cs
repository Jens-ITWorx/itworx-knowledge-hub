using ItWorx.KnowledgeHub.Application.Knowledge;
using ItWorx.KnowledgeHub.Domain.PersonalKnowledge;

namespace ItWorx.KnowledgeHub.Application.PersonalKnowledge.UseCases;

public sealed record FavoritesSnapshot(int Version, IReadOnlyList<PersonalPageEntry> Items);

public enum FavoriteChangeStatus
{
    Success,
    PageNotFound,
    PreconditionFailed,
    LimitReached
}

public sealed record FavoriteChangeResult(FavoriteChangeStatus Status, FavoritesSnapshot? Snapshot)
{
    public static FavoriteChangeResult Failure(FavoriteChangeStatus status) => new(status, null);
}

public sealed record ChangeFavoriteCommand(Guid WorkspaceId, Guid UserId, Guid PageId, int ExpectedVersion);

/// <summary>Reads the caller's own favourites. Only pages that are still readable —
/// same workspace, not trashed — are returned.</summary>
public sealed class GetFavoritesUseCase(IPersonalKnowledgeRepository repository)
{
    public async Task<FavoritesSnapshot> ExecuteAsync(Guid workspaceId, Guid userId, CancellationToken cancellationToken)
    {
        var version = await repository.GetFavoritesVersionAsync(workspaceId, userId, cancellationToken);
        var items = await repository.GetFavoritePagesAsync(workspaceId, userId, cancellationToken);
        return new FavoritesSnapshot(version, items);
    }
}

/// <summary>Adds a readable page to the caller's favourites under a collection ETag.
/// Adding an existing favourite is an idempotent no-op that still requires a current
/// ETag, so a stale client learns about the newer collection.</summary>
public sealed class AddFavoriteUseCase(
    IPersonalKnowledgeRepository repository,
    IPageRepository pages,
    TimeProvider timeProvider)
{
    public async Task<FavoriteChangeResult> ExecuteAsync(ChangeFavoriteCommand command, CancellationToken cancellationToken)
    {
        var page = await pages.FindAsync(command.PageId, cancellationToken);
        if (page is null || page.WorkspaceId != command.WorkspaceId || page.IsTrashed)
        {
            return FavoriteChangeResult.Failure(FavoriteChangeStatus.PageNotFound);
        }

        var now = timeProvider.GetUtcNow();
        var collection = await repository.FindFavoritesAsync(command.WorkspaceId, command.UserId, cancellationToken);
        var currentVersion = collection?.Version ?? 0;
        if (currentVersion != command.ExpectedVersion)
        {
            return FavoriteChangeResult.Failure(FavoriteChangeStatus.PreconditionFailed);
        }

        if (collection is null)
        {
            collection = PersonalFavorites.Create(command.WorkspaceId, command.UserId, now);
            repository.AddFavorites(collection);
        }

        var outcome = collection.Add(command.PageId, now);
        if (outcome == FavoriteMutationOutcome.LimitReached)
        {
            return FavoriteChangeResult.Failure(FavoriteChangeStatus.LimitReached);
        }

        if (outcome == FavoriteMutationOutcome.Changed
            && !await repository.SaveFavoritesAsync(cancellationToken))
        {
            return FavoriteChangeResult.Failure(FavoriteChangeStatus.PreconditionFailed);
        }

        var items = await repository.GetFavoritePagesAsync(command.WorkspaceId, command.UserId, cancellationToken);
        return new FavoriteChangeResult(FavoriteChangeStatus.Success, new FavoritesSnapshot(collection.Version, items));
    }
}

/// <summary>Removes a page from the caller's favourites under a collection ETag. The
/// page does not need to be readable any more: a user may always clean up their own
/// list, including entries for pages that were trashed in the meantime.</summary>
public sealed class RemoveFavoriteUseCase(IPersonalKnowledgeRepository repository, TimeProvider timeProvider)
{
    public async Task<FavoriteChangeResult> ExecuteAsync(ChangeFavoriteCommand command, CancellationToken cancellationToken)
    {
        var collection = await repository.FindFavoritesAsync(command.WorkspaceId, command.UserId, cancellationToken);
        var currentVersion = collection?.Version ?? 0;
        if (currentVersion != command.ExpectedVersion)
        {
            return FavoriteChangeResult.Failure(FavoriteChangeStatus.PreconditionFailed);
        }

        if (collection is not null
            && collection.Remove(command.PageId, timeProvider.GetUtcNow()) == FavoriteMutationOutcome.Changed
            && !await repository.SaveFavoritesAsync(cancellationToken))
        {
            return FavoriteChangeResult.Failure(FavoriteChangeStatus.PreconditionFailed);
        }

        var items = await repository.GetFavoritePagesAsync(command.WorkspaceId, command.UserId, cancellationToken);
        return new FavoriteChangeResult(FavoriteChangeStatus.Success, new FavoritesSnapshot(collection?.Version ?? 0, items));
    }
}

public enum RecordVisitStatus
{
    Recorded,
    PageNotFound
}

/// <summary>Records that the caller opened a readable page. Never creates a revision.</summary>
public sealed class RecordPageVisitUseCase(
    IPersonalKnowledgeRepository repository,
    IPageRepository pages,
    TimeProvider timeProvider)
{
    public async Task<RecordVisitStatus> ExecuteAsync(
        Guid workspaceId,
        Guid userId,
        Guid pageId,
        CancellationToken cancellationToken)
    {
        var page = await pages.FindAsync(pageId, cancellationToken);
        if (page is null || page.WorkspaceId != workspaceId || page.IsTrashed)
        {
            return RecordVisitStatus.PageNotFound;
        }

        await repository.RecordVisitAsync(
            workspaceId, userId, pageId, timeProvider.GetUtcNow(), RecentPageVisit.RetainedPerUser, cancellationToken);
        return RecordVisitStatus.Recorded;
    }
}

public sealed class GetRecentPagesUseCase(IPersonalKnowledgeRepository repository)
{
    public const int DefaultLimit = 25;

    public static bool IsValidLimit(int limit) => limit is >= 1 and <= RecentPageVisit.RetainedPerUser;

    public Task<IReadOnlyList<PersonalPageEntry>> ExecuteAsync(
        Guid workspaceId,
        Guid userId,
        int limit,
        CancellationToken cancellationToken)
    {
        if (!IsValidLimit(limit))
        {
            throw new ArgumentOutOfRangeException(nameof(limit));
        }

        return repository.GetRecentPagesAsync(workspaceId, userId, limit, cancellationToken);
    }
}
