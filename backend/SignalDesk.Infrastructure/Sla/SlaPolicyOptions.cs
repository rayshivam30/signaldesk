namespace SignalDesk.Infrastructure.Sla;

public sealed class SlaPolicyOptions
{
    public const string SectionName = "SlaPolicies";

    // Keys use "CustomerTier:Priority" (for example, "Enterprise:Urgent").
    public Dictionary<string, SlaTargetOptions> Targets { get; set; } = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Standard:Low"] = new(240, 2880), ["Standard:Medium"] = new(120, 1440),
        ["Standard:High"] = new(60, 480), ["Standard:Urgent"] = new(15, 240),
        ["Premium:Low"] = new(120, 1440), ["Premium:Medium"] = new(60, 720),
        ["Premium:High"] = new(30, 240), ["Premium:Urgent"] = new(10, 120),
        ["Enterprise:Low"] = new(60, 720), ["Enterprise:Medium"] = new(30, 360),
        ["Enterprise:High"] = new(15, 120), ["Enterprise:Urgent"] = new(5, 60),
    };
}

public sealed record SlaTargetOptions(int FirstResponseMinutes, int ResolutionMinutes);
