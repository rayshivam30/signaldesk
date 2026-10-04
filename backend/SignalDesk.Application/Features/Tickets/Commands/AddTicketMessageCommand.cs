using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SignalDesk.Application.Common.Exceptions;
using SignalDesk.Application.Common.Interfaces;
using SignalDesk.Application.Features.Tickets.DTOs;
using SignalDesk.Domain.Entities;
using SignalDesk.Domain.Enums;

namespace SignalDesk.Application.Features.Tickets.Commands;

// ---------------------
// Command Definition
// ---------------------
public record AddTicketMessageCommand(
    Guid TicketId,
    Guid? SenderUserId,
    string SenderType,
    MessageType MessageType,
    bool IsCustomerVisible,
    string Body
) : IRequest<TicketMessageDto>;

// ---------------------
// Validator
// ---------------------
public class AddTicketMessageCommandValidator : AbstractValidator<AddTicketMessageCommand>
{
    public AddTicketMessageCommandValidator()
    {
        RuleFor(x => x.TicketId).NotEmpty();
        RuleFor(x => x.Body).NotEmpty().MaximumLength(10000).WithMessage("Message body is required and must be under 10,000 characters.");
        RuleFor(x => x.MessageType).IsInEnum().WithMessage("Invalid message type.");
        RuleFor(x => x.SenderType).NotEmpty().MaximumLength(50);
    }
}

// ---------------------
// Handler
// ---------------------
public class AddTicketMessageCommandHandler : IRequestHandler<AddTicketMessageCommand, TicketMessageDto>
{
    private readonly IApplicationDbContext _db;

    public AddTicketMessageCommandHandler(IApplicationDbContext db)
    {
        _db = db;
    }

    public async Task<TicketMessageDto> Handle(AddTicketMessageCommand request, CancellationToken cancellationToken)
    {
        var ticket = await _db.Tickets
            .FirstOrDefaultAsync(t => t.Id == request.TicketId, cancellationToken);

        if (ticket is null)
            throw new NotFoundException(nameof(Ticket), request.TicketId);

        if (ticket.Status == TicketStatus.Closed)
            throw new ConflictException("Cannot add a message to a closed ticket.");

        var message = new TicketMessage
        {
            TicketId = ticket.Id,
            OrganizationId = ticket.OrganizationId,
            SenderUserId = request.SenderUserId,
            SenderType = request.SenderType,
            MessageType = request.MessageType,
            IsCustomerVisible = request.IsCustomerVisible,
            Body = request.Body
        };

        _db.TicketMessages.Add(message);

        // Drive ticket state transitions based on message type
        var previousStatus = ticket.Status;
        var now = DateTimeOffset.UtcNow;
        if (request.MessageType == MessageType.AgentReply && request.IsCustomerVisible)
        {
            // Record first response if not yet recorded
            if (ticket.FirstRespondedAt is null)
                ticket.FirstRespondedAt = now;

            ticket.Status = TicketStatus.WaitingForCustomer;
        }
        else if (request.MessageType == MessageType.CustomerMessage &&
                 ticket.Status == TicketStatus.WaitingForCustomer)
        {
            if (ticket.ResolutionSlaPausedAt is { } pausedAt)
            {
                var pausedDuration = now - pausedAt;
                ticket.ResolutionSlaPausedSeconds += Math.Max(0, (long)pausedDuration.TotalSeconds);
                if (ticket.ResolutionDeadline is { } deadline)
                    ticket.ResolutionDeadline = deadline + pausedDuration;
                ticket.ResolutionSlaPausedAt = null;
            }
            ticket.Status = TicketStatus.InProgress;
        }

        if (request.MessageType == MessageType.AgentReply && request.IsCustomerVisible &&
            ticket.ResolutionSlaPausedAt is null)
            ticket.ResolutionSlaPausedAt = now;
        else if (ticket.Status == TicketStatus.Assigned)
        {
            ticket.Status = TicketStatus.InProgress;
        }

        if (ticket.Status != previousStatus)
        {
            _db.TicketEvents.Add(new TicketEvent
            {
                TicketId = ticket.Id,
                OrganizationId = ticket.OrganizationId,
                EventType = "TicketStatusChanged",
                PayloadJson = $"{{\"from\":\"{previousStatus}\",\"to\":\"{ticket.Status}\",\"reason\":\"MessageAdded\"}}"
            });
        }

        _db.TicketEvents.Add(new TicketEvent
        {
            TicketId = ticket.Id,
            OrganizationId = ticket.OrganizationId,
            EventType = "TicketMessageAdded",
            PayloadJson = $"{{\"messageId\":\"{message.Id}\",\"type\":\"{request.MessageType}\",\"senderType\":\"{request.SenderType}\"}}"
        });

        await _db.SaveChangesAsync(cancellationToken);

        return new TicketMessageDto(
            message.Id,
            message.TicketId,
            message.SenderUserId,
            message.SenderType,
            message.MessageType,
            message.IsCustomerVisible,
            message.Body,
            message.CreatedAt
        );
    }
}
