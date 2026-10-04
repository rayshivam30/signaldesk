namespace SignalDesk.Application.Features.Knowledge.DTOs;

public record KnowledgeArticleDto(
    Guid Id,
    Guid OrganizationId,
    string Title,
    string Category,
    string Content,
    string Status,
    int Version,
    DateTimeOffset? PublishedAt,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);
