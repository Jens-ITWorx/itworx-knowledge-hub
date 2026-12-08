namespace ItWorx.KnowledgeHub.Contracts.Knowledge;

public sealed record BacklinkEntry(Guid Id, string Title, string Slug, string DocumentType);

public sealed record BacklinksResponse(IReadOnlyList<BacklinkEntry> Items);
