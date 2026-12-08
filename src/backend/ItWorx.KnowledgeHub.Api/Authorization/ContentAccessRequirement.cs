using ItWorx.KnowledgeHub.Domain.Identity;
using Microsoft.AspNetCore.Authorization;

namespace ItWorx.KnowledgeHub.Api.Authorization;

/// <summary>
/// Satisfied by either a cookie-authenticated human whose workspace role is at least
/// <see cref="MinimumRole"/> (the original M1 <c>WorkspaceRoleRequirement</c> check), or
/// a bearer-token-authenticated service account carrying <see cref="RequiredScope"/>.
/// Scopes never bypass this — a service token with the right scope still only reaches
/// exactly the endpoints it is checked against, and every endpoint independently
/// re-verifies (M6-A02: "tested against horizontal and vertical privilege
/// escalation").
/// </summary>
public sealed class ContentAccessRequirement(WorkspaceRole minimumRole, string requiredScope) : IAuthorizationRequirement
{
    public WorkspaceRole MinimumRole { get; } = minimumRole;

    public string RequiredScope { get; } = requiredScope;
}
