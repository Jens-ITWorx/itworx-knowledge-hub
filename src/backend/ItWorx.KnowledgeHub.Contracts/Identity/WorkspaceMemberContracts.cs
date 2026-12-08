namespace ItWorx.KnowledgeHub.Contracts.Identity;

/// <summary>Minimal, picker-safe projection of a workspace member — no role, no
/// enabled/last-login/created-at (those remain Administrator-only via
/// `GET /admin/users`). Any authenticated Reader may look up members by name/email to
/// select an owner, but never learns anything about accounts outside the workspace or
/// disabled accounts (docs/adr/ADR-029-v2-r5-final-hardening.md).</summary>
public sealed record WorkspaceMemberSummary(Guid Id, string DisplayName, string Email);

public sealed record WorkspaceMemberListResponse(IReadOnlyList<WorkspaceMemberSummary> Items);
