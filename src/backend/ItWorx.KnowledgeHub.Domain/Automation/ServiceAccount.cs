namespace ItWorx.KnowledgeHub.Domain.Automation;

/// <summary>
/// A scoped, revocable automation identity — never a full user account
/// (docs/09-api-contract.md "Service account", docs/24-mcp-readiness.md). Not
/// documented in docs/07-domain-model.md's original Knowledge/Projects/Decisions/
/// Runbooks sections; modeled here from the API contract's explicit field list
/// (ADR-015).
/// </summary>
public sealed class ServiceAccount
{
    private ServiceAccount(
        Guid id, Guid workspaceId, string name, string description, bool enabled,
        Guid createdBy, DateTimeOffset createdAt, DateTimeOffset? disabledAt)
    {
        Id = id;
        WorkspaceId = workspaceId;
        Name = name;
        Description = description;
        Enabled = enabled;
        CreatedBy = createdBy;
        CreatedAt = createdAt;
        DisabledAt = disabledAt;
    }

    public Guid Id { get; }

    public Guid WorkspaceId { get; }

    public string Name { get; private set; }

    public string Description { get; private set; }

    public bool Enabled { get; private set; }

    public Guid CreatedBy { get; }

    public DateTimeOffset CreatedAt { get; }

    public DateTimeOffset? DisabledAt { get; private set; }

    public static ServiceAccount Create(Guid workspaceId, string name, string description, Guid createdBy, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        return new ServiceAccount(Guid.NewGuid(), workspaceId, name.Trim(), description?.Trim() ?? string.Empty, true, createdBy, now, null);
    }

    public void Disable(DateTimeOffset now)
    {
        if (!Enabled)
        {
            return;
        }

        Enabled = false;
        DisabledAt = now;
    }

    public void Enable()
    {
        Enabled = true;
        DisabledAt = null;
    }
}
