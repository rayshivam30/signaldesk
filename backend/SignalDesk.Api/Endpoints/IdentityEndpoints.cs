using System.Net.Mail;
using System.Text.Json;
using System.Text.RegularExpressions;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SignalDesk.Api.Security;
using SignalDesk.Application.Common.Exceptions;
using SignalDesk.Application.Common.Interfaces;
using SignalDesk.Application.Common.Models;
using SignalDesk.Application.Features.Users.DTOs;
using SignalDesk.Application.Features.Users.Queries;
using SignalDesk.Domain.Entities;
using SignalDesk.Domain.Enums;

namespace SignalDesk.Api.Endpoints;

public static partial class IdentityEndpoints
{
    public static void MapIdentityEndpoints(this IEndpointRouteBuilder app)
    {
        var auth = app.MapGroup("/api/v1/auth").WithTags("Identity");

        auth.MapPost("/register-organization", RegisterOrganization)
            .AllowAnonymous()
            .RequireRateLimiting("registration")
            .WithSummary("Create an organization and its first admin account")
            .Produces<AuthResponse>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status409Conflict);

        auth.MapPost("/login", Login)
            .AllowAnonymous()
            .RequireRateLimiting("login")
            .WithSummary("Authenticate an organization user")
            .Produces<AuthResponse>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        auth.MapGet("/me", (HttpContext context) => Results.Ok(new
            {
                userId = context.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
                    ?? context.User.FindFirst("sub")?.Value,
                organizationId = context.User.FindFirst("tenant_id")?.Value,
                email = context.User.FindFirst(System.Security.Claims.ClaimTypes.Email)?.Value,
                name = context.User.Identity?.Name,
                role = context.User.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value
            }))
            .RequireAuthorization();

        var users = app.MapGroup("/api/v1/organization/users")
            .WithTags("Identity");

        users.MapPost("/", CreateUser)
            .WithSummary("Create a tenant user")
            .RequireAuthorization("OrganizationAdmin")
            .Produces<UserSummary>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status409Conflict);

        users.MapGet("/", async (IMediator mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(new GetUsersQuery(), ct);
            return Results.Ok(new ApiResponse<IReadOnlyList<UserDto>> { Data = result });
        })
            .WithSummary("List all users in the organization")
            .RequireAuthorization("TicketAssignment")
            .Produces<ApiResponse<IReadOnlyList<UserDto>>>();
    }

    private static async Task<IResult> RegisterOrganization(
        RegisterOrganizationRequest request,
        IApplicationDbContext db,
        ITenantContext tenantContext,
        IPasswordHasher<User> passwordHasher,
        IAccessTokenService tokenService,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        ValidateAccount(request.OrganizationName, request.OrganizationSlug, request.FullName, request.Email, request.Password, requireOrganization: true);

        var slug = request.OrganizationSlug.Trim().ToLowerInvariant();
        var email = NormalizeEmail(request.Email);
        if (await db.Organizations.AnyAsync(o => o.Slug == slug, cancellationToken))
            throw new ConflictException("An organization with that slug already exists.");

        var organization = new Organization
        {
            Name = request.OrganizationName.Trim(),
            Slug = slug
        };
        var user = new User
        {
            OrganizationId = organization.Id,
            Email = email,
            FullName = request.FullName.Trim(),
            Role = UserRole.OrganizationAdmin,
            Status = "Active"
        };
        user.PasswordHash = passwordHasher.HashPassword(user, request.Password);

        tenantContext.SetTenant(organization.Id);
        db.Organizations.Add(organization);
        db.Users.Add(user);
        db.AuditLogs.Add(CreateAudit(
            organization.Id,
            user.Id,
            "OrganizationRegistered",
            "Organization",
            organization.Id.ToString(),
            new { organization.Slug, user.Email },
            context));
        await db.SaveChangesAsync(cancellationToken);

        return Results.Created(
            $"/api/v1/organizations/{organization.Id}",
            CreateAuthResponse(user, tokenService));
    }

    private static async Task<IResult> Login(
        LoginRequest request,
        IApplicationDbContext db,
        ITenantContext tenantContext,
        IPasswordHasher<User> passwordHasher,
        IAccessTokenService tokenService,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.OrganizationSlug) || !IsValidEmail(request.Email) || string.IsNullOrEmpty(request.Password))
            throw new ValidationException(new[]
            {
                new FluentValidation.Results.ValidationFailure("Credentials", "Organization slug, email, and password are required.")
            });

        var organization = await db.Organizations
            .SingleOrDefaultAsync(o => o.Slug == request.OrganizationSlug.Trim().ToLowerInvariant(), cancellationToken);
        if (organization is null)
            return Results.Unauthorized();

        tenantContext.SetTenant(organization.Id);
        var email = NormalizeEmail(request.Email);
        var user = await db.Users.SingleOrDefaultAsync(
            u => u.Email == email,
            cancellationToken);

        var verification = user is null
            ? PasswordVerificationResult.Failed
            : passwordHasher.VerifyHashedPassword(user, user.PasswordHash, request.Password);

        if (user is null || user.Status != "Active" || organization.Status != "Active" || verification == PasswordVerificationResult.Failed)
        {
            db.AuditLogs.Add(CreateAudit(
                organization.Id,
                null,
                "LoginFailed",
                "User",
                "login",
                new { outcome = "failed" },
                context));
            await db.SaveChangesAsync(cancellationToken);
            return Results.Unauthorized();
        }

        if (verification == PasswordVerificationResult.SuccessRehashNeeded)
            user.PasswordHash = passwordHasher.HashPassword(user, request.Password);

        db.AuditLogs.Add(CreateAudit(
            organization.Id,
            user.Id,
            "LoginSucceeded",
            "User",
            user.Id.ToString(),
            new { user.Role },
            context));
        await db.SaveChangesAsync(cancellationToken);

        return Results.Ok(CreateAuthResponse(user, tokenService));
    }

    private static async Task<IResult> CreateUser(
        CreateUserRequest request,
        IApplicationDbContext db,
        ITenantContext tenantContext,
        IPasswordHasher<User> passwordHasher,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        if (!tenantContext.OrganizationId.HasValue)
            return Results.Unauthorized();

        ValidateAccount(null, null, request.FullName, request.Email, request.Password, requireOrganization: false);
        if (!Enum.IsDefined(request.Role))
            throw new ValidationException(new[]
            {
                new FluentValidation.Results.ValidationFailure(nameof(request.Role), "The selected role is not supported.")
            });

        var email = NormalizeEmail(request.Email);
        if (await db.Users.AnyAsync(u => u.Email == email, cancellationToken))
            throw new ConflictException("A user with that email already exists in this organization.");

        var user = new User
        {
            OrganizationId = tenantContext.OrganizationId.Value,
            Email = email,
            FullName = request.FullName.Trim(),
            Role = request.Role,
            Status = "Active"
        };
        user.PasswordHash = passwordHasher.HashPassword(user, request.Password);

        db.Users.Add(user);
        db.AuditLogs.Add(CreateAudit(
            tenantContext.OrganizationId.Value,
            ParseUserId(context),
            "UserCreated",
            "User",
            user.Id.ToString(),
            new { user.Email, role = user.Role.ToString() },
            context));
        await db.SaveChangesAsync(cancellationToken);

        return Results.Created($"/api/v1/organization/users/{user.Id}", new UserSummary(
            user.Id,
            user.OrganizationId,
            user.Email,
            user.FullName,
            user.Role,
            user.Status));
    }

    private static AuthResponse CreateAuthResponse(User user, IAccessTokenService tokenService)
    {
        var token = tokenService.Issue(user);
        return new AuthResponse(
            token.Token,
            token.ExpiresAt,
            new UserSummary(user.Id, user.OrganizationId, user.Email, user.FullName, user.Role, user.Status));
    }

    private static AuditLog CreateAudit(
        Guid organizationId,
        Guid? actorId,
        string action,
        string resourceType,
        string resourceId,
        object details,
        HttpContext context) => new()
        {
            OrganizationId = organizationId,
            UserId = actorId,
            Action = action,
            ResourceType = resourceType,
            ResourceId = resourceId,
            DetailsJson = JsonSerializer.Serialize(details),
            IpAddress = context.Connection.RemoteIpAddress?.ToString() ?? "unknown"
        };

    private static Guid? ParseUserId(HttpContext context)
    {
        var id = context.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
            ?? context.User.FindFirst("sub")?.Value;
        return Guid.TryParse(id, out var userId) ? userId : null;
    }

    private static void ValidateAccount(
        string? organizationName,
        string? organizationSlug,
        string fullName,
        string email,
        string password,
        bool requireOrganization)
    {
        var errors = new List<FluentValidation.Results.ValidationFailure>();
        if (requireOrganization)
        {
            if (string.IsNullOrWhiteSpace(organizationName) || organizationName.Length > 200)
                errors.Add(new(nameof(organizationName), "Organization name is required and must be at most 200 characters."));
            if (string.IsNullOrWhiteSpace(organizationSlug) || organizationSlug.Length > 100 || !OrganizationSlugRegex().IsMatch(organizationSlug.Trim()))
                errors.Add(new(nameof(organizationSlug), "Use a slug containing lowercase letters, numbers, and single hyphens."));
        }
        if (string.IsNullOrWhiteSpace(fullName) || fullName.Trim().Length > 150)
            errors.Add(new(nameof(fullName), "Full name is required and must be at most 150 characters."));
        if (!IsValidEmail(email))
            errors.Add(new(nameof(email), "A valid email address is required."));
        if (string.IsNullOrEmpty(password) || password.Length < 12 || password.Length > 128)
            errors.Add(new(nameof(password), "Password must be between 12 and 128 characters."));

        if (errors.Count > 0)
            throw new ValidationException(errors);
    }

    private static bool IsValidEmail(string? email) =>
        !string.IsNullOrWhiteSpace(email) && email.Length <= 255 && MailAddress.TryCreate(email, out _);

    private static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();

    [GeneratedRegex("^[a-z0-9]+(?:-[a-z0-9]+)*$")]
    private static partial Regex OrganizationSlugRegex();
}

public sealed record RegisterOrganizationRequest(
    string OrganizationName,
    string OrganizationSlug,
    string FullName,
    string Email,
    string Password);

public sealed record LoginRequest(string OrganizationSlug, string Email, string Password);

public sealed record CreateUserRequest(string FullName, string Email, string Password, UserRole Role);

public sealed record UserSummary(
    Guid Id,
    Guid OrganizationId,
    string Email,
    string FullName,
    UserRole Role,
    string Status);

public sealed record AuthResponse(string AccessToken, DateTimeOffset ExpiresAt, UserSummary User);
