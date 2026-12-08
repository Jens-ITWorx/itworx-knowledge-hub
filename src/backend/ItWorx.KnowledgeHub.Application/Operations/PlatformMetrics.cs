using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace ItWorx.KnowledgeHub.Application.Operations;

/// <summary>Closed dimensions only: no actor, SQL, source URL, document, path or correlation label.</summary>
public sealed class PlatformMetrics : IDisposable
{
    private readonly Meter meter = new("ItWorx.KnowledgeHub.Platform");
    private readonly Counter<long> operations;
    private readonly Histogram<double> duration;
    private readonly Histogram<long> records;
    private QueueState? queueState;
    private OperationalAges? operationalAges;

    public PlatformMetrics()
    {
        operations = meter.CreateCounter<long>("platform_operations_total");
        duration = meter.CreateHistogram<double>("platform_operation_duration_seconds", "s");
        records = meter.CreateHistogram<long>("platform_operation_records");
        meter.CreateObservableGauge("platform_jobs", ObserveJobs);
        meter.CreateObservableGauge("platform_queue_age_seconds", ObserveQueueAge, "s");
        meter.CreateObservableGauge("platform_evidence_age_seconds", ObserveEvidenceAges, "s");
    }

    public void SetQueueState(long queued, long running, long failed, double? oldestPendingAgeSeconds) =>
        Volatile.Write(ref queueState, new QueueState(Math.Max(0, queued), Math.Max(0, running), Math.Max(0, failed), ValidAge(oldestPendingAgeSeconds)));

    public void SetOperationalAges(double? ingestionAge, double? inventoryAge, double? backupAge) =>
        Volatile.Write(ref operationalAges, new OperationalAges(ValidAge(ingestionAge), ValidAge(inventoryAge), ValidAge(backupAge)));

    public void ClearSnapshots()
    {
        Volatile.Write(ref queueState, null);
        Volatile.Write(ref operationalAges, null);
    }

    private static double? ValidAge(double? age) => age is { } value && double.IsFinite(value) ? Math.Max(0, value) : null;

    private IEnumerable<System.Diagnostics.Metrics.Measurement<long>> ObserveJobs()
    {
        if (Volatile.Read(ref queueState) is not { } state) yield break;
        yield return new(state.Queued, new KeyValuePair<string, object?>("state", "queued"));
        yield return new(state.Running, new KeyValuePair<string, object?>("state", "running"));
        yield return new(state.Failed, new KeyValuePair<string, object?>("state", "failed"));
    }

    private IEnumerable<System.Diagnostics.Metrics.Measurement<double>> ObserveQueueAge()
    {
        if (Volatile.Read(ref queueState)?.OldestPendingAge is { } age)
            yield return new(age, new KeyValuePair<string, object?>("queue", "jobs"));
    }

    private IEnumerable<System.Diagnostics.Metrics.Measurement<double>> ObserveEvidenceAges()
    {
        if (Volatile.Read(ref operationalAges) is not { } ages) yield break;
        if (ages.Ingestion is { } ingestion) yield return new(ingestion, new KeyValuePair<string, object?>("evidence", "ingestion_queue"));
        if (ages.Inventory is { } inventory) yield return new(inventory, new KeyValuePair<string, object?>("evidence", "inventory"));
        if (ages.Backup is { } backup) yield return new(backup, new KeyValuePair<string, object?>("evidence", "backup"));
    }

    private sealed record QueueState(long Queued, long Running, long Failed, double? OldestPendingAge);
    private sealed record OperationalAges(double? Ingestion, double? Inventory, double? Backup);

    public void Record(string operation, string outcome, double seconds, long recordCount = 0)
    {
        var tags = new TagList
        {
            { "operation", operation is "database" or "search" or "inventory" or "backup" or "job" ? operation : "other" },
            { "outcome", outcome is "success" or "failure" or "cancelled" ? outcome : "other" }
        };
        operations.Add(1, tags);
        duration.Record(double.IsFinite(seconds) ? Math.Max(0, seconds) : 0, tags);
        records.Record(Math.Max(0, recordCount), tags);
    }

    public Measurement Start(string operation) => new(this, operation);
    public void Dispose() => meter.Dispose();

    public sealed class Measurement(PlatformMetrics owner, string operation) : IDisposable
    {
        private readonly long started = Stopwatch.GetTimestamp();
        private string outcome = "failure";
        private long records;
        public void Complete(long recordCount = 0) { outcome = "success"; records = recordCount; }
        public void Cancel() => outcome = "cancelled";
        public void Dispose() => owner.Record(operation, outcome, Stopwatch.GetElapsedTime(started).TotalSeconds, records);
    }
}
