using FluentValidation;
using MediatR;
using SignalDesk.Application.Common.Interfaces;
using SignalDesk.Application.Features.Knowledge.DTOs;
using SignalDesk.Domain.Entities;

namespace SignalDesk.Application.Features.Knowledge.Commands;

// ---------------------
// Command
// ---------------------
public record CreateArticleCommand(
    string Title,
    string Category,
    string Content
) : IRequest<KnowledgeArticleDto>;

// ---------------------
// Validator
// ---------------------
public class CreateArticleCommandValidator : AbstractValidator<CreateArticleCommand>
{
    public const int MaximumContentLength = 100_000;

    public CreateArticleCommandValidator()
    {
        RuleFor(x => x.Title).NotEmpty().MaximumLength(300)
            .WithMessage("Title is required (max 300 characters).");
        RuleFor(x => x.Category).NotEmpty().MaximumLength(100)
            .WithMessage("Category is required (max 100 characters).");
        RuleFor(x => x.Content).NotEmpty().MaximumLength(MaximumContentLength)
            .WithMessage($"Content is required and must be no more than {MaximumContentLength} characters.");
    }
}

// ---------------------
// Handler
// ---------------------
public class CreateArticleCommandHandler : IRequestHandler<CreateArticleCommand, KnowledgeArticleDto>
{
    private readonly IApplicationDbContext _db;

    public CreateArticleCommandHandler(IApplicationDbContext db) => _db = db;

    public async Task<KnowledgeArticleDto> Handle(CreateArticleCommand request, CancellationToken cancellationToken)
    {
        var article = new KnowledgeArticle
        {
            Title    = request.Title.Trim(),
            Category = request.Category.Trim(),
            Content  = request.Content.Trim(),
            Status   = "Draft",
            Version  = 1
        };

        _db.KnowledgeArticles.Add(article);
        await _db.SaveChangesAsync(cancellationToken);

        return ToDto(article);
    }

    internal static KnowledgeArticleDto ToDto(KnowledgeArticle a) => new(
        a.Id, a.OrganizationId, a.Title, a.Category, a.Content,
        a.Status, a.Version, a.PublishedAt, a.CreatedAt, a.UpdatedAt);
}
