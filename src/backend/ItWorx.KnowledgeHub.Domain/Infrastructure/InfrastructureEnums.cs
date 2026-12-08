namespace ItWorx.KnowledgeHub.Domain.Infrastructure;

public enum InventoryPresence
{
    Proposed,
    Present,
    Missing,
    Archived
}

public enum FactConfidence
{
    Low,
    Medium,
    High
}

public enum InfrastructureObjectKind
{
    Host,
    Service,
    Component,
    Endpoint,
    Network,
    Volume,
    Database,
    Deployment,
    Backup
}

public enum HealthState
{
    Unknown,
    Healthy,
    Degraded,
    Unhealthy,
    Stopped
}

public enum InventoryChangeKind
{
    Added,
    Updated,
    Missing,
    Restored
}
