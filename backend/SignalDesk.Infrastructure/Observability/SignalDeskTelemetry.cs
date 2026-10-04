using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Collections.Concurrent;

namespace SignalDesk.Infrastructure.Observability;

public static class SignalDeskTelemetry
{
    public const string InstrumentationName = "SignalDesk";
    public static readonly ActivitySource Activities = new(InstrumentationName);
    public static readonly Meter Meter = new(InstrumentationName);

    public static readonly Counter<long> WorkerItems = Meter.CreateCounter<long>(
        "signaldesk.worker.items", description: "Background worker items by worker and outcome.");
    public static readonly Histogram<double> WorkerDuration = Meter.CreateHistogram<double>(
        "signaldesk.worker.duration", "ms", "Background worker operation duration.");
    public static readonly Counter<long> WorkerErrors = Meter.CreateCounter<long>(
        "signaldesk.worker.errors", description: "Background worker failures.");
    public static readonly Counter<long> OutboxMessages = Meter.CreateCounter<long>(
        "signaldesk.outbox.messages", description: "Outbox messages by delivery outcome.");
    public static readonly Counter<long> AiRuns = Meter.CreateCounter<long>(
        "signaldesk.ai.runs", description: "AI triage runs by outcome.");
    public static readonly Histogram<double> AiLatency = Meter.CreateHistogram<double>(
        "signaldesk.ai.latency", "ms", "AI triage provider latency.");

    private static long _outboxPending;
    public static readonly ObservableGauge<long> OutboxPending = Meter.CreateObservableGauge(
        "signaldesk.outbox.pending", () => Interlocked.Read(ref _outboxPending),
        description: "Current pending transactional outbox rows.");

    public static void SetOutboxPending(long pending) => Interlocked.Exchange(ref _outboxPending, pending);

    private static readonly ConcurrentDictionary<string, double> DependencyStatus = new(StringComparer.Ordinal);
    public static readonly ObservableGauge<double> DependencyHealth = Meter.CreateObservableGauge(
        "signaldesk.dependency.health",
        () => DependencyStatus.Select(pair => new Measurement<double>(pair.Value,
            new KeyValuePair<string, object?>("dependency", pair.Key))),
        description: "Latest dependency health check (1 healthy, 0 unhealthy).");
    public static readonly Histogram<double> DependencyCheckDuration = Meter.CreateHistogram<double>(
        "signaldesk.dependency.health_check.duration", "ms", "Dependency health check duration.");

    public static void RecordDependencyHealth(string name, bool healthy, double durationMs)
    {
        DependencyStatus[name] = healthy ? 1 : 0;
        DependencyCheckDuration.Record(durationMs, new KeyValuePair<string, object?>("dependency", name));
    }
}
