using SignalDesk.Application.Features.Knowledge.Commands;
using SignalDesk.Application.Features.Tickets.Commands;
using SignalDesk.Domain.Enums;

namespace SignalDesk.Tests;

public sealed class InputLimitTests
{
    [Fact]
    public void CreateTicket_RejectsOversizedDescription()
    {
        var command = new CreateTicketCommand(Guid.NewGuid(), "Subject",
            new string('x', CreateTicketCommandValidator.MaximumDescriptionLength + 1), TicketPriority.Medium);

        var result = new CreateTicketCommandValidator().Validate(command);

        Assert.Contains(result.Errors, error => error.PropertyName == nameof(command.Description));
    }

    [Fact]
    public void CreateArticle_RejectsOversizedContent()
    {
        var command = new CreateArticleCommand("Title", "Category",
            new string('x', CreateArticleCommandValidator.MaximumContentLength + 1));

        var result = new CreateArticleCommandValidator().Validate(command);

        Assert.Contains(result.Errors, error => error.PropertyName == nameof(command.Content));
    }

    [Fact]
    public void UpdateArticle_RejectsOversizedContent()
    {
        var command = new UpdateArticleCommand(Guid.NewGuid(), "Title", "Category",
            new string('x', CreateArticleCommandValidator.MaximumContentLength + 1));

        var result = new UpdateArticleCommandValidator().Validate(command);

        Assert.Contains(result.Errors, error => error.PropertyName == nameof(command.Content));
    }
}
