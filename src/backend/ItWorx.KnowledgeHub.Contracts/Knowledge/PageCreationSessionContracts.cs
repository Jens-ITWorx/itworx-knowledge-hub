namespace ItWorx.KnowledgeHub.Contracts.Knowledge;

public sealed record BeginPageCreationSessionRequest(Guid? ParentPageId);

public sealed record PageCreationSessionResponse(Guid SessionId, DateTimeOffset ExpiresAt);

public sealed record CommitPageCreationSessionRequest(
    string Title, string? DocumentType, string? Markdown, IReadOnlyList<string>? Tags);

public sealed record DiscardPageCreationSessionResponse(int AttachmentsRemoved);
