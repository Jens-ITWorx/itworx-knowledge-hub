namespace ItWorx.KnowledgeHub.Domain.Projects;

/// <summary>docs/15-project-hub.md: "The UI must distinguish reported agent/user claims
/// from validated evidence."</summary>
public enum ProjectUpdateVerificationStatus
{
    Reported = 0,
    Verified = 1,
    Superseded = 2
}
