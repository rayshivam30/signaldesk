namespace SignalDesk.Application.Common.Interfaces;

/// <summary>
/// Generates dense vector embeddings from text.
/// Used to embed knowledge articles and ticket descriptions for semantic search.
/// </summary>
public interface IEmbeddingService
{
    /// <summary>
    /// Returns an embedding vector for the given text.
    /// Throws on provider errors; callers should handle graceful degradation.
    /// </summary>
    Task<float[]> EmbedAsync(string text, CancellationToken cancellationToken = default);
}
