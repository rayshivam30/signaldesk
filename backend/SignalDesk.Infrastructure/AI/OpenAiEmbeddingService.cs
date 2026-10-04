using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SignalDesk.Application.Common.Interfaces;

namespace SignalDesk.Infrastructure.AI;

/// <summary>
/// Calls the OpenAI Embeddings API (text-embedding-3-small, 1536 dims).
/// Used to generate vectors for knowledge articles and RAG retrieval.
/// </summary>
public sealed class OpenAiEmbeddingService : IEmbeddingService
{
    private readonly HttpClient _httpClient;
    private readonly AiOptions _options;
    private readonly ILogger<OpenAiEmbeddingService> _logger;

    private const string EmbeddingModel = "text-embedding-3-small";

    public OpenAiEmbeddingService(
        HttpClient httpClient,
        IOptions<AiOptions> options,
        ILogger<OpenAiEmbeddingService> logger)
    {
        _httpClient = httpClient;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<float[]> EmbedAsync(string text, CancellationToken cancellationToken = default)
    {
        _httpClient.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", _options.ApiKey);

        var requestBody = new
        {
            model = EmbeddingModel,
            input = text[..Math.Min(text.Length, 8000)] // stay within token budget
        };

        var response = await _httpClient.PostAsJsonAsync(
            $"{_options.BaseUrl}/embeddings",
            requestBody,
            cancellationToken);

        var rawJson = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            _logger.LogError("Embedding API returned {Status}: {Body}", response.StatusCode, rawJson);
            throw new HttpRequestException($"Embedding API returned {(int)response.StatusCode}: {rawJson}");
        }

        var doc = JsonDocument.Parse(rawJson);
        var embeddingArray = doc.RootElement
            .GetProperty("data")[0]
            .GetProperty("embedding");

        var vector = new float[embeddingArray.GetArrayLength()];
        int i = 0;
        foreach (var element in embeddingArray.EnumerateArray())
            vector[i++] = element.GetSingle();

        return vector;
    }
}
