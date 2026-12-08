namespace ItWorx.KnowledgeHub.Api.Security;

/// <summary>Named rate-limiting policies (docs/12-auth-security.md — separate isolated
/// policies per sensitive area).</summary>
public static class RateLimitPolicies
{
    public const string Setup = "setup";
    public const string Login = "login";
    public const string Recovery = "recovery";
    public const string SourceUpload = "source-upload";
    public const string Search = "search";
    public const string JobCreation = "job-creation";
}
