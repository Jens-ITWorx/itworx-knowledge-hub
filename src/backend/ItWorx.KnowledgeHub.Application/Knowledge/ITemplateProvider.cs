using ItWorx.KnowledgeHub.Domain.Knowledge;

namespace ItWorx.KnowledgeHub.Application.Knowledge;

public sealed record PageTemplate(string Key, string Name, string Description, DocumentType DocumentType, string MarkdownBody);

/// <summary>Provides the built-in document templates
/// (docs/27-acceptance-matrix.md, M2-A06: study note, runbook, ADR, troubleshooting).
/// </summary>
public interface ITemplateProvider
{
    IReadOnlyList<PageTemplate> ListTemplates();

    PageTemplate? FindTemplate(string key);
}
