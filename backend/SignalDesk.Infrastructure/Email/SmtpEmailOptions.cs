namespace SignalDesk.Infrastructure.Email;

public sealed class SmtpEmailOptions
{
    public const string SectionName = "Email:Smtp";
    public string? Host { get; set; }
    public int Port { get; set; } = 587;
    public bool UseSsl { get; set; } = true;
    public string? Username { get; set; }
    public string? Password { get; set; }
    public string FromAddress { get; set; } = "noreply@signaldesk.local";
    public string FromName { get; set; } = "SignalDesk";
    public string PublicWebUrl { get; set; } = "http://localhost:5173";
}

public sealed class InboundEmailOptions
{
    public const string SectionName = "Email:Inbound";
    public string SharedSecret { get; set; } = string.Empty;
}
