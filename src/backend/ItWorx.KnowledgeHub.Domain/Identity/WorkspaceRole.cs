namespace ItWorx.KnowledgeHub.Domain.Identity;

/// <summary>
/// Workspace-scoped authorization role. Values are ordered so that
/// <c>actual &gt;= required</c> comparisons express "at least this role".
/// Service accounts are never assigned a <see cref="WorkspaceRole"/>; they carry
/// explicit scopes instead (see docs/12-auth-security.md).
/// </summary>
public enum WorkspaceRole
{
    Reader = 0,
    Editor = 1,
    Administrator = 2
}
