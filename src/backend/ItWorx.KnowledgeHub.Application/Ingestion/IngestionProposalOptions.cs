namespace ItWorx.KnowledgeHub.Application.Ingestion;

/// <summary>Server-owned limits for the disabled-by-default trusted intake feature.</summary>
public sealed class IngestionProposalOptions
{
    public const string SectionName = "IngestionProposal";
    public bool Enabled { get; init; }
    public int MaximumSourceCount { get; init; } = 20;
    public long MaximumSourceBytes { get; init; } = 104857600;
    public int FailedRetryLimit { get; init; } = 3;
}
