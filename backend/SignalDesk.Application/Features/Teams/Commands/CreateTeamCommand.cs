using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SignalDesk.Application.Common.Exceptions;
using SignalDesk.Application.Common.Interfaces;
using SignalDesk.Application.Features.Teams.DTOs;
using SignalDesk.Domain.Entities;

namespace SignalDesk.Application.Features.Teams.Commands;

// ---------------------
// Command Definition
// ---------------------
public record CreateTeamCommand(string Name, string? Description) : IRequest<TeamDto>;

// ---------------------
// Validator
// ---------------------
public class CreateTeamCommandValidator : AbstractValidator<CreateTeamCommand>
{
    public CreateTeamCommandValidator()
    {
        RuleFor(x => x.Name)
            .NotEmpty().MaximumLength(150)
            .WithMessage("Team name is required (max 150 characters).");
        RuleFor(x => x.Description)
            .MaximumLength(500).When(x => x.Description is not null)
            .WithMessage("Description must be under 500 characters.");
    }
}

// ---------------------
// Handler
// ---------------------
public class CreateTeamCommandHandler : IRequestHandler<CreateTeamCommand, TeamDto>
{
    private readonly IApplicationDbContext _db;

    public CreateTeamCommandHandler(IApplicationDbContext db)
    {
        _db = db;
    }

    public async Task<TeamDto> Handle(CreateTeamCommand request, CancellationToken cancellationToken)
    {
        if (await _db.Teams.AnyAsync(t => t.Name == request.Name.Trim(), cancellationToken))
            throw new ConflictException("A team with that name already exists in this organization.");

        var team = new Team
        {
            Name = request.Name.Trim(),
            Description = request.Description?.Trim() ?? string.Empty
        };

        _db.Teams.Add(team);
        await _db.SaveChangesAsync(cancellationToken);

        return new TeamDto(team.Id, team.OrganizationId, team.Name, team.Description, team.CreatedAt);
    }
}
