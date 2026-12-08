using System.Diagnostics.Metrics;

namespace ItWorx.KnowledgeHub.Application.Ingestion;

/// <summary>Ingestion metrics deliberately expose only closed, low-cardinality labels.</summary>
public sealed class IngestionMetrics(Meter meter)
{
    private readonly Counter<long> proposals = meter.CreateCounter<long>("ingestion_proposals_total");
    private readonly Histogram<double> stageDuration = meter.CreateHistogram<double>("ingestion_stage_duration_seconds", unit: "s");
    private readonly Histogram<double> reviewDuration = meter.CreateHistogram<double>("ingestion_review_duration_seconds", unit: "s");
    private readonly Counter<long> publications = meter.CreateCounter<long>("ingestion_publications_total");
    private readonly Counter<long> sourceRetentionCleanup = meter.CreateCounter<long>("ingestion_source_retention_cleanup_total");

    public void RecordProposal(string outcome, string problemType) => proposals.Add(1, Tags("proposal", outcome, problemType));

    public void RecordStageDuration(string stage, string outcome, double seconds) =>
        stageDuration.Record(Math.Max(0, seconds), Tags(stage, outcome, "none"));

    public void RecordReviewDuration(string outcome, double seconds) =>
        reviewDuration.Record(Math.Max(0, seconds), Tags("review", outcome, "none"));

    public void RecordPublication(string outcome, string problemType) => publications.Add(1, Tags("publication", outcome, problemType));

    public void RecordRetentionSuccess() => RecordRetention("success", "none");

    public void RecordRetentionNoop() => RecordRetention("noop", "none");

    public void RecordRetentionFailure() => RecordRetention("failure", "unexpected");

    private void RecordRetention(string outcome, string problemType) => sourceRetentionCleanup.Add(1,
        new KeyValuePair<string, object?>("stage", "retention"),
        new KeyValuePair<string, object?>("outcome", outcome),
        new KeyValuePair<string, object?>("problem_type", problemType));

    private static KeyValuePair<string, object?>[] Tags(string stage, string outcome, string problemType) =>
    [
        new("stage", stage is "proposal" or "source_staging" or "analysis" or "review" or "publication" ? stage : "other"),
        new("outcome", outcome is "success" or "failure" or "noop" ? outcome : "other"),
        new("problem_type", problemType is "none" or "validation" or "rejected" or "unexpected" ? problemType : "other")
    ];
}
