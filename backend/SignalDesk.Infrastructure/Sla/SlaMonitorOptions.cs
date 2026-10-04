namespace SignalDesk.Infrastructure.Sla;

public sealed class SlaMonitorOptions
{
    public const string SectionName = "SlaMonitor";
    public int PollingIntervalSeconds { get; set; } = 60;
    public int RiskWindowMinutes { get; set; } = 15;
}
