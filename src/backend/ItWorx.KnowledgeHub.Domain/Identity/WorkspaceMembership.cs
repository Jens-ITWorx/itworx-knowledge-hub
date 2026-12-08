namespace ItWorx.KnowledgeHub.Domain.Identity;

/// <summary>
/// Connects an interactive user to a workspace role. Service accounts are never
/// represented as a membership; they carry explicit scopes instead.
/// </summary>
public sealed class WorkspaceMembership
{
    private WorkspaceMembership(
        Guid id,
        Guid workspaceId,
        Guid userId,
        WorkspaceRole role,
        DateTimeOffset createdAt,
        DateTimeOffset updatedAt)
    {
        Id = id;
        WorkspaceId = workspaceId;
        UserId = userId;
        Role = role;
        CreatedAt = createdAt;
        UpdatedAt = updatedAt;
    }

    public Guid Id { get; private set; }

    public Guid WorkspaceId { get; private set; }

    public Guid UserId { get; private set; }

    public WorkspaceRole Role { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static WorkspaceMembership Create(
        Guid workspaceId,
        Guid userId,
        WorkspaceRole role,
        DateTimeOffset createdAt)
    {
        return new WorkspaceMembership(
            Guid.NewGuid(),
            workspaceId,
            userId,
            role,
            createdAt,
            createdAt);
    }

    public void ChangeRole(WorkspaceRole role, DateTimeOffset updatedAt)
    {
        Role = role;
        UpdatedAt = updatedAt;
    }
}
