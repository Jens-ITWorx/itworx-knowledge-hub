namespace ItWorx.KnowledgeHub.Api.Security;

/// <summary>Named rate-limiting policies (docs/12-auth-security.md — separate isolated
/// policies per sensitive area).</summary>
public static class RateLimitPolicies
{
    public const string Setup = "setup";
    public const string Login = "login";

    /// <summary>External sign-in and linking (ADR-043). Each provider round trip uses
    /// two requests and the credential check itself happens at the provider.</summary>
    public const string ExternalLogin = "external-login";
    public const string Recovery = "recovery";
    public const string SourceUpload = "source-upload";
    public const string Search = "search";
    public const string JobCreation = "job-creation";
    public const string PersonalNavigation = "personal-navigation";

    /// <summary>Workspace-wide label operations and their previews (M12).</summary>
    public const string Curation = "curation";
}
