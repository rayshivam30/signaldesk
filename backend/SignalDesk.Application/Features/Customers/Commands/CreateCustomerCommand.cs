using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SignalDesk.Application.Common.Exceptions;
using SignalDesk.Application.Common.Interfaces;
using SignalDesk.Application.Features.Customers.DTOs;
using SignalDesk.Domain.Entities;

namespace SignalDesk.Application.Features.Customers.Commands;

// ---------------------
// Command Definition
// ---------------------
public record CreateCustomerCommand(
    string Email,
    string Name,
    string? Company,
    string? Tier
) : IRequest<CustomerDto>;

// ---------------------
// Validator
// ---------------------
public class CreateCustomerCommandValidator : AbstractValidator<CreateCustomerCommand>
{
    public CreateCustomerCommandValidator()
    {
        RuleFor(x => x.Email)
            .NotEmpty().EmailAddress().MaximumLength(255)
            .WithMessage("A valid email address is required (max 255 characters).");
        RuleFor(x => x.Name)
            .NotEmpty().MaximumLength(150)
            .WithMessage("Customer name is required (max 150 characters).");
        RuleFor(x => x.Company)
            .MaximumLength(150).When(x => x.Company is not null)
            .WithMessage("Company name must be under 150 characters.");
        RuleFor(x => x.Tier)
            .Must(tier => tier is null or "Standard" or "Premium" or "Enterprise")
            .WithMessage("Tier must be Standard, Premium, or Enterprise.");
    }
}

// ---------------------
// Handler
// ---------------------
public class CreateCustomerCommandHandler : IRequestHandler<CreateCustomerCommand, CustomerDto>
{
    private readonly IApplicationDbContext _db;

    public CreateCustomerCommandHandler(IApplicationDbContext db)
    {
        _db = db;
    }

    public async Task<CustomerDto> Handle(CreateCustomerCommand request, CancellationToken cancellationToken)
    {
        var email = request.Email.Trim().ToLowerInvariant();

        if (await _db.Customers.AnyAsync(c => c.Email == email, cancellationToken))
            throw new ConflictException("A customer with that email already exists in this organization.");

        var customer = new Customer
        {
            Email = email,
            Name = request.Name.Trim(),
            Company = request.Company?.Trim() ?? string.Empty,
            Tier = request.Tier ?? "Standard"
        };

        _db.Customers.Add(customer);
        await _db.SaveChangesAsync(cancellationToken);

        return new CustomerDto(
            customer.Id,
            customer.OrganizationId,
            customer.Email,
            customer.Name,
            customer.Company,
            customer.Tier,
            customer.CreatedAt);
    }
}
