using ItWorx.KnowledgeHub.Domain.Knowledge;
using ItWorx.KnowledgeHub.Domain.PersonalKnowledge;

namespace ItWorx.KnowledgeHub.Application.PersonalKnowledge;

/// <summary>A readable page in a personal navigation list, with the time it was
/// favourited or last visited.</summary>
public sealed record PersonalPageEntry(
    Guid PageId,
    Guid? ParentPageId,
    string Title,
    string Slug,
    DocumentType DocumentType,
    DateTimeOffset At);

public interface IPersonalKnowledgeRepository
{
    /// <summary>Loads the tracked collection, including its items, for mutation.</summary>
    Task<PersonalFavorites?> FindFavoritesAsync(Guid workspaceId, Guid userId, CancellationToken cancellationToken);

    /// <summary>The persisted collection version, or 0 when the user never saved one.</summary>
    Task<int> GetFavoritesVersionAsync(Guid workspaceId, Guid userId, CancellationToken cancellationToken);

    void AddFavorites(PersonalFavorites collection);

    /// <summary>Favourites whose page still exists in the workspace and is not in the
    /// trash, ordered by title and then ID. Favourites of unreadable pages are retained
    /// but never returned.</summary>
    Task<IReadOnlyList<PersonalPageEntry>> GetFavoritePagesAsync(
        Guid workspaceId,
        Guid userId,
        CancellationToken cancellationToken);

    /// <summary>Returns false for an optimistic-concurrency or first-insert race.</summary>
    Task<bool> SaveFavoritesAsync(CancellationToken cancellationToken);

    /// <summary>Atomically upserts the visit and trims the user's history to
    /// <paramref name="retain"/> entries.</summary>
    Task RecordVisitAsync(
        Guid workspaceId,
        Guid userId,
        Guid pageId,
        DateTimeOffset visitedAt,
        int retain,
        CancellationToken cancellationToken);

    /// <summary>Most recent first (ties broken by page ID), readable pages only.</summary>
    Task<IReadOnlyList<PersonalPageEntry>> GetRecentPagesAsync(
        Guid workspaceId,
        Guid userId,
        int limit,
        CancellationToken cancellationToken);
}
