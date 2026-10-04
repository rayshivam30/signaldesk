namespace SignalDesk.Infrastructure.Sla;

public sealed class AutoCloseOptions
{
    public const string SectionName = "AutoClose";
    public int IdleHours { get; set; } = 48;
    public int PollIntervalMinutes { get; set; } = 5;
}
