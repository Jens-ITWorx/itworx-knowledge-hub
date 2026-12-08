namespace ItWorx.KnowledgeHub.Domain.Projects;

/// <summary>Connects a project to a page with a role. The page remains canonical; this
/// row stores only the relationship, never a copy of content
/// (docs/15-project-hub.md).</summary>
public sealed class ProjectDocument
{
    private ProjectDocument(Guid id, Guid projectId, Guid pageId, ProjectDocumentRole role, Guid linkedBy, DateTimeOffset createdAt)
    {
        Id = id;
        ProjectId = projectId;
        PageId = pageId;
        Role = role;
        LinkedBy = linkedBy;
        CreatedAt = createdAt;
    }

    public Guid Id { get; }

    public Guid ProjectId { get; }

    public Guid PageId { get; }

    public ProjectDocumentRole Role { get; }

    public Guid LinkedBy { get; }

    public DateTimeOffset CreatedAt { get; }

    public static ProjectDocument Create(Guid projectId, Guid pageId, ProjectDocumentRole role, Guid linkedBy, DateTimeOffset now) =>
        new(Guid.NewGuid(), projectId, pageId, role, linkedBy, now);
}
