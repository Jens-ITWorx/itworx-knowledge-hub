using Microsoft.AspNetCore.Identity;

namespace ItWorx.KnowledgeHub.Infrastructure.Persistence;

/// <summary>
/// The ASP.NET Core Identity-backed interactive account row. Global Identity roles are
/// intentionally unused: authorization is workspace-scoped through
/// <c>WorkspaceMembership.Role</c> instead (see docs/12-auth-security.md).
/// </summary>
public sealed class ApplicationUser : IdentityUser<Guid>
{
    public required string DisplayName { get; set; }

    /// <summary>Application-level enabled flag, distinct from Identity's lockout
    /// mechanism. Checked both at sign-in (<see cref="ApplicationUserConfirmation"/>)
    /// and on every request (cookie <c>OnValidatePrincipal</c>) so disabling a user
    /// invalidates existing sessions immediately rather than only at next login.</summary>
    public bool Enabled { get; set; } = true;

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public DateTimeOffset? LastLoginAt { get; set; }
}
