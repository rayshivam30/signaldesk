namespace SignalDesk.Infrastructure.AI;

/// <summary>
/// Configuration for the AI analysis provider.
/// Bind from the "AI" configuration section.
/// Non-development deployments must supply ApiKey via environment variable AI__ApiKey.
/// </summary>
public sealed class AiOptions
{
    public const string SectionName = "AI";

    /// <summary>OpenAI / compatible provider base URL.</summary>
    public string BaseUrl { get; set; } = "https://api.openai.com/v1";

    /// <summary>API key — never commit a real key; inject via environment variable.</summary>
    public string ApiKey { get; set; } = string.Empty;

    /// <summary>Model identifier, e.g. "gpt-4o-mini".</summary>
    public string Model { get; set; } = "gpt-4o-mini";

    /// <summary>Max tokens for the completion response.</summary>
    public int MaxTokens { get; set; } = 1024;

    /// <summary>Request timeout in seconds.</summary>
    public int TimeoutSeconds { get; set; } = 30;
}
