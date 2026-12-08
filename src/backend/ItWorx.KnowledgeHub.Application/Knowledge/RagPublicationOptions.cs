namespace ItWorx.KnowledgeHub.Application.Knowledge;

/// <summary>Configuration the RAG publication manifest needs to shape a response —
/// bound by Infrastructure's DI registration from <c>KnowledgeHub:PrimaryLocale</c>
/// and <c>KnowledgeHub:BaseUrl</c>, never read directly from <c>IConfiguration</c> here
/// to respect the Application/Infrastructure boundary (mirrors
/// <see cref="PageCreationSessionOptions"/>).</summary>
public sealed class RagPublicationOptions
{
    /// <summary>The locale a page is published under when it declares no
    /// <c>locale:</c> tag of its own (docs/32-rag-publication-convention.md) — never
    /// silently English.</summary>
    public required string PrimaryLocale { get; init; }

    /// <summary>The externally reachable origin used to build each item's
    /// <c>canonicalUrl</c> (e.g. <c>https://kennis.itworx.example</c>), with no
    /// trailing slash.</summary>
    public required string BaseUrl { get; init; }
}
