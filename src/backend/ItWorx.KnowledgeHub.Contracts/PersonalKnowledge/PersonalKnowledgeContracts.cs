namespace ItWorx.KnowledgeHub.Contracts.PersonalKnowledge;

/// <summary>A readable page in the caller's personal navigation. <paramref name="At"/>
/// is the time the page was favourited or last visited.</summary>
public sealed record PersonalPageItem(
    Guid PageId,
    Guid? ParentPageId,
    string Title,
    string Slug,
    string DocumentType,
    DateTimeOffset At);

/// <summary>The caller's own favourites. <see cref="ETag"/> versions the whole
/// collection and must be sent as <c>If-Match</c> on every change.</summary>
public sealed record FavoritesResponse(string ETag, IReadOnlyList<PersonalPageItem> Items);

public sealed record RecentPagesResponse(IReadOnlyList<PersonalPageItem> Items);
