namespace ItWorx.KnowledgeHub.Domain.Jobs;

public enum BackgroundJobType
{
    CourseTagging,
    Backup,

    /// <summary>Mirrors one Gitea document source (M13, ADR-045).</summary>
    GitDocumentSync
}
