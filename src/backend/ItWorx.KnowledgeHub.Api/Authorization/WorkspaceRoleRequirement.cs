using ItWorx.KnowledgeHub.Domain.Identity;
using Microsoft.AspNetCore.Authorization;

namespace ItWorx.KnowledgeHub.Api.Authorization;

/// <summary>Satisfied when the signed-in user's role in the default workspace is at
/// least <see cref="MinimumRole"/> (docs/12-auth-security.md — enforced server-side in
/// Application/API, never only by hiding UI).</summary>
public sealed class WorkspaceRoleRequirement(WorkspaceRole minimumRole) : IAuthorizationRequirement
{
    public WorkspaceRole MinimumRole { get; } = minimumRole;
}
