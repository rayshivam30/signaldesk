using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;
using System.Text;
using SignalDesk.Application.Common.Exceptions;
using SignalDesk.Application.Common.Interfaces;
using SignalDesk.Application.Features.Tickets.DTOs;
using SignalDesk.Domain.Entities;
using SignalDesk.Domain.Enums;

namespace SignalDesk.Application.Features.Tickets.Commands;

// ---------------------
// Command Definition
// ---------------------
public record CreateTicketCommand(
    Guid CustomerId,
    string Subject,
    string Description,
    TicketPriority Priority,
    string? IdempotencyKey = null
) : IRequest<TicketDto>;

// ---------------------
// Validator
// ---------------------
public class CreateTicketCommandValidator : AbstractValidator<CreateTicketCommand>
{
    public const int MaximumDescriptionLength = 50_000;

    public CreateTicketCommandValidator()
    {
        RuleFor(x => x.CustomerId).NotEmpty().WithMessage("Customer is required.");
        RuleFor(x => x.Subject).NotEmpty().MaximumLength(300).WithMessage("Subject is required and must be under 300 characters.");
        RuleFor(x => x.Description).NotEmpty().MaximumLength(MaximumDescriptionLength)
            .WithMessage($"Description is required and must be no more than {MaximumDescriptionLength} characters.");
        RuleFor(x => x.Priority).IsInEnum().WithMessage("Invalid priority value.");
        RuleFor(x => x.IdempotencyKey).MaximumLength(200).When(x => x.IdempotencyKey is not null);
    }
}

// ---------------------
// Handler
// ---------------------
public class CreateTicketCommandHandler : IRequestHandler<CreateTicketCommand, TicketDto>
{
    private readonly IApplicationDbContext _db;
    private readonly IOutboxService _outbox;
    private readonly ISlaPolicyService _slaPolicy;

    public CreateTicketCommandHandler(IApplicationDbContext db, IOutboxService outbox, ISlaPolicyService slaPolicy)
    {
        _db = db;
        _outbox = outbox;
        _slaPolicy = slaPolicy;
    }

    public async Task<TicketDto> Handle(CreateTicketCommand request, CancellationToken cancellationToken)
    {
        var requestHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            $"{request.CustomerId:N}\n{request.Subject.Trim()}\n{request.Description.Trim()}\n{request.Priority}")));
        if (!string.IsNullOrWhiteSpace(request.IdempotencyKey))
        {
            var existing = await _db.Tickets.Include(ticket => ticket.Customer)
                .FirstOrDefaultAsync(ticket => ticket.IdempotencyKey == request.IdempotencyKey, cancellationToken);
            if (existing is not null)
            {
                if (existing.IdempotencyRequestHash != requestHash)
                    throw new ConflictException("This Idempotency-Key was already used with a different ticket request.");
                return ToDto(existing, existing.Customer!);
            }
        }

        var customer = await _db.Customers
            .FirstOrDefaultAsync(c => c.Id == request.CustomerId, cancellationToken);

        if (customer is null)
            throw new NotFoundException(nameof(Customer), request.CustomerId);

        var createdAt = DateTimeOffset.UtcNow;
        var deadlines = await _slaPolicy.GetDeadlinesAsync(customer.OrganizationId, request.Priority,
            customer.Tier, createdAt, cancellationToken);
        var ticket = new Ticket
        {
            CustomerId = request.CustomerId,
            Subject = request.Subject,
            Description = request.Description,
            Priority = request.Priority,
            Status = TicketStatus.Open,
            IdempotencyKey = string.IsNullOrWhiteSpace(request.IdempotencyKey) ? null : request.IdempotencyKey,
            IdempotencyRequestHash = string.IsNullOrWhiteSpace(request.IdempotencyKey) ? null : requestHash,
            FirstResponseDeadline = deadlines.FirstResponseDeadline,
            ResolutionDeadline = deadlines.ResolutionDeadline,
        };

        _db.Tickets.Add(ticket);

        // Append domain event log
        _db.TicketEvents.Add(new TicketEvent
        {
            TicketId = ticket.Id,
            OrganizationId = ticket.OrganizationId,
            EventType = "TicketCreated",
            PayloadJson = $"{{\"priority\":\"{request.Priority}\",\"customerId\":\"{request.CustomerId}\"}}"
        });

        // Enqueue outbox event for async downstream processing (AI triage, search indexing)
        _outbox.Enqueue(
            eventType: "TicketCreated",
            aggregateType: "Ticket",
            aggregateId: ticket.Id.ToString(),
            organizationId: ticket.OrganizationId,
            payload: new
            {
                ticketId = ticket.Id,
                subject = ticket.Subject,
                priority = ticket.Priority.ToString(),
                customerId = ticket.CustomerId
            });

        await _db.SaveChangesAsync(cancellationToken);

        return ToDto(ticket, customer);
    }

    private static TicketDto ToDto(Ticket ticket, Customer customer) => new(
            ticket.Id,
            ticket.TicketNumber,
            ticket.OrganizationId,
            ticket.CustomerId,
            customer.Name,
            customer.Email,
            null, null, null, null,
            ticket.Subject,
            ticket.Description,
            ticket.Status,
            ticket.Priority,
            ticket.FirstResponseDeadline,
            ticket.ResolutionDeadline,
            ticket.FirstRespondedAt,
            ticket.ResolvedAt,
            ticket.CreatedAt,
            ticket.UpdatedAt) { Version = ticket.Version, ResolutionSlaPausedAt = ticket.ResolutionSlaPausedAt };
}
