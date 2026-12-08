namespace ItWorx.KnowledgeHub.Domain.Automation;

/// <summary>
/// The stable, append-only set of service-account scopes (docs/09-api-contract.md
/// "Core scopes"). Scopes never bypass workspace/content authorization — they only
/// narrow what an already-authenticated service account may attempt.
/// </summary>
public static class Scopes
{
    public const string KnowledgeRead = "knowledge:read";
    public const string KnowledgeSearch = "knowledge:search";
    public const string PagesRead = "pages:read";
    public const string PagesWrite = "pages:write";
    public const string ProjectsRead = "projects:read";
    public const string ProjectsWrite = "projects:write";
    public const string ProjectUpdatesAppend = "project-updates:append";
    public const string DecisionsRead = "decisions:read";
    public const string DecisionsWrite = "decisions:write";
    public const string RunbooksRead = "runbooks:read";

    /// <summary>Not present in docs/09-api-contract.md's "Core scopes" list, even
    /// though docs/24-mcp-readiness.md explicitly lists "create runbook" as a required
    /// controlled-write capability — an apparent gap in the source spec. Added here as
    /// an additive, backward-compatible correction (docs/09-api-contract.md
    /// "Versioning policy": "Additive compatible fields may appear within v1"),
    /// recorded in ADR-015.</summary>
    public const string RunbooksWrite = "runbooks:write";
    public const string AttachmentsRead = "attachments:read";
    public const string AttachmentsWrite = "attachments:write";
    public const string ImportsRead = "imports:read";
    public const string ImportsExecute = "imports:execute";
    public const string AuditRead = "audit:read";
    public const string SystemRead = "system:read";
    public const string InfrastructureRead = "infrastructure:read";
    public const string InfrastructureWrite = "infrastructure:write";
    public const string IngestionWrite = "ingestion:write";

    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal)
    {
        KnowledgeRead, KnowledgeSearch, PagesRead, PagesWrite, ProjectsRead, ProjectsWrite,
        ProjectUpdatesAppend, DecisionsRead, DecisionsWrite, RunbooksRead, RunbooksWrite, AttachmentsRead,
        AttachmentsWrite, ImportsRead, ImportsExecute, AuditRead, SystemRead, InfrastructureRead, InfrastructureWrite,
        IngestionWrite
    };

    public static bool IsValid(string scope) => All.Contains(scope);
}
