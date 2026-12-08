namespace ItWorx.KnowledgeHub.Contracts.Knowledge;

public sealed record PreviewMarkdownRequest(string Markdown);

public sealed record PreviewMarkdownResponse(string RenderedHtml);
