using System.Net.Mail;
using System.Text.Json;
using System.Text.RegularExpressions;
using MediatR;
using Microsoft.AspNetCore.Identity;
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

        auth.MapPost("/refresh", Refresh)
            .AllowAnonymous()
            .RequireRateLimiting("login")
            .WithSummary("Rotate the current refresh token and issue a new access cookie");

        auth.MapPost("/forgot-password", ForgotPassword)
            .AllowAnonymous().RequireRateLimiting("login")
            .WithSummary("Send a password reset link without revealing whether the account exists");
        auth.MapPost("/set-password", SetPassword)
            .AllowAnonymous().RequireRateLimiting("login")
            .WithSummary("Set a password using a single-use reset or invitation token");

        auth.MapPost("/mfa/setup", SetupMfa).RequireAuthorization()
            .WithSummary("Create a TOTP authenticator enrollment secret");
        auth.MapGet("/mfa/status", async (HttpContext context, IApplicationDbContext db, CancellationToken ct) =>
        {
            var user = await CurrentUser(context, db, ct);
            return user is null ? Results.Unauthorized() : Results.Ok(new { enabled = user.MfaEnabled });
        }).RequireAuthorization();
        auth.MapPost("/mfa/confirm", ConfirmMfa).RequireAuthorization()
            .WithSummary("Confirm and enable TOTP multi-factor authentication");
        auth.MapPost("/mfa/disable", DisableMfa).RequireAuthorization()
            .WithSummary("Disable TOTP after verifying a current code");

        auth.MapPost("/logout", Logout)
            .AllowAnonymous()
            .WithSummary("Revoke the current refresh token and clear session cookies");

        auth.MapPost("/logout-all", LogoutAll)
            .RequireAuthorization()
            .WithSummary("Revoke all refresh sessions for the current user");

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

        users.MapPost("/invite", InviteUser)
            .WithSummary("Invite a user by email with a one-time password setup link")
            .RequireAuthorization("OrganizationAdmin");

        users.MapPost("/{userId:guid}/resend-invite", ResendInvite)
            .WithSummary("Rotate and resend a pending user invitation")
            .RequireAuthorization("OrganizationAdmin");

        users.MapGet("/", async (IMediator mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(new GetUsersQuery(), ct);
            return Results.Ok(new ApiResponse<IReadOnlyList<UserDto>> { Data = result });
        })
            .WithSummary("List all users in the organization")
            .RequireAuthorization("TicketAssignment")
            .Produces<ApiResponse<IReadOnlyList<UserDto>>>();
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

    private static string ClientIp(HttpContext context) => context.Connection.RemoteIpAddress?.ToString() ?? "unknown";

    [GeneratedRegex("^[a-z0-9]+(?:-[a-z0-9]+)*$")]
    private static partial Regex OrganizationSlugRegex();
}

public sealed record RegisterOrganizationRequest(
    string OrganizationName,
    string OrganizationSlug,
    string FullName,
    string Email,
    string Password);

public sealed record ForgotPasswordRequest(string OrganizationSlug, string Email);
public sealed record SetPasswordRequest(string Token, string Password);
public sealed record InviteUserRequest(string FullName, string Email, UserRole Role, Guid? CustomerId = null);

public sealed record LoginRequest(string OrganizationSlug, string Email, string Password, string? MfaCode = null);
public sealed record MfaCodeRequest(string Code);

public sealed record CreateUserRequest(string FullName, string Email, string Password, UserRole Role, Guid? CustomerId = null);

public sealed record UserSummary(
    Guid Id,
    Guid OrganizationId,
    string Email,
    string FullName,
    UserRole Role,
    string Status);

public sealed record AuthResponse(DateTimeOffset ExpiresAt, UserSummary User);
