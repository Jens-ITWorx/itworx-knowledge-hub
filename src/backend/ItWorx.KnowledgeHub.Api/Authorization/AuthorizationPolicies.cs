namespace ItWorx.KnowledgeHub.Api.Authorization;

public static class AuthorizationPolicies
{
    public const string RequireReader = "RequireReader";
    public const string RequireEditor = "RequireEditor";
    public const string RequireAdministrator = "RequireAdministrator";
    public const string IngestionWrite = "IngestionWrite";
    public const string IngestionReview = "IngestionReview";
}
