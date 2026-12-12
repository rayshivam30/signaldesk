using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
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
    string Body,
    string? IdempotencyKey = null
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
        RuleFor(x => x.IdempotencyKey).MaximumLength(200).When(x => x.IdempotencyKey is not null);
    }
}

// ---------------------
// Handler
// ---------------------
public class AddTicketMessageCommandHandler : IRequestHandler<AddTicketMessageCommand, TicketMessageDto>
{
    private readonly IApplicationDbContext _db;

    private readonly ISlaPolicyService? _sla;
    private readonly ReopenPolicy _policy;

    public AddTicketMessageCommandHandler(IApplicationDbContext db, ISlaPolicyService? sla = null, ReopenPolicy? policy = null)
    {
        _db = db;
        _sla = sla;
        _policy = policy ?? new();
    }

    public async Task<TicketMessageDto> Handle(AddTicketMessageCommand request, CancellationToken cancellationToken)
    {
        var requestHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            $"{request.TicketId:N}\n{request.SenderType}\n{request.MessageType}\n{request.IsCustomerVisible}\n{request.Body.Trim()}")));
        if (!string.IsNullOrWhiteSpace(request.IdempotencyKey))
        {
            var existing = await _db.TicketMessages.FirstOrDefaultAsync(message =>
                message.TicketId == request.TicketId && message.IdempotencyKey == request.IdempotencyKey, cancellationToken);
            if (existing is not null)
            {
                if (existing.IdempotencyRequestHash != requestHash)
                    throw new ConflictException("This Idempotency-Key was already used with a different message request.");
                return ToDto(existing);
            }
        }

        var ticket = await _db.Tickets.Include(t => t.Customer)
            .FirstOrDefaultAsync(t => t.Id == request.TicketId, cancellationToken);

        if (ticket is null)
            throw new NotFoundException(nameof(Ticket), request.TicketId);

        if (ticket.Status == TicketStatus.Closed)
            throw new ConflictException("Cannot add a message to a closed ticket.");

        var previousStatus = ticket.Status;
        if (previousStatus == TicketStatus.Resolved)
        {
            if (request.MessageType != MessageType.CustomerMessage || _sla is null)
                throw new ConflictException("Reopen this ticket before adding a message.");
            await TicketLifecycle.ReopenAsync(ticket, _db, _sla, _policy, "Customer replied", cancellationToken);
        }
        ticket.UpdatedAt = DateTimeOffset.UtcNow;
        var message = new TicketMessage
        {
            TicketId = ticket.Id,
            OrganizationId = ticket.OrganizationId,
            SenderUserId = request.SenderUserId,
            SenderType = request.SenderType,
            MessageType = request.MessageType,
            IsCustomerVisible = request.IsCustomerVisible,
            Body = request.Body,
            IdempotencyKey = string.IsNullOrWhiteSpace(request.IdempotencyKey) ? null : request.IdempotencyKey,
            IdempotencyRequestHash = string.IsNullOrWhiteSpace(request.IdempotencyKey) ? null : requestHash
        };

        _db.TicketMessages.Add(message);

        // Drive ticket state transitions based on message type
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

        if (request.MessageType == MessageType.AgentReply && request.IsCustomerVisible)
        {
            var customer = await _db.Customers.AsNoTracking()
                .Where(c => c.Id == ticket.CustomerId)
                .Select(c => new { c.Email, c.Name })
                .FirstOrDefaultAsync(cancellationToken);

            if (customer is not null && !string.IsNullOrWhiteSpace(customer.Email))
            {
                _db.OutboxMessages.Add(new OutboxMessage
                {
                    OrganizationId = ticket.OrganizationId,
                    EventType = "TicketReplyEmailRequested",
                    AggregateType = "Ticket",
                    AggregateId = ticket.Id.ToString(),
                    CorrelationId = request.IdempotencyKey ?? Guid.NewGuid().ToString("N"),
                    TraceParent = Activity.Current?.Id,
                    PayloadJson = JsonSerializer.Serialize(new
                    {
                        ticketId = ticket.Id,
                        ticketNumber = ticket.TicketNumber,
                        subject = ticket.Subject,
                        recipientEmail = customer.Email,
                        body = request.Body
                    })
                });
            }
        }

        await _db.SaveChangesAsync(cancellationToken);

        return ToDto(message);
    }

    private static TicketMessageDto ToDto(TicketMessage message) => new(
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
