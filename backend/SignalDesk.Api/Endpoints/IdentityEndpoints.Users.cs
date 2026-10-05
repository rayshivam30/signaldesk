using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SignalDesk.Application.Common.Exceptions;
using SignalDesk.Application.Common.Interfaces;
using SignalDesk.Domain.Entities;
using SignalDesk.Domain.Enums;
using SignalDesk.Infrastructure.Email;

namespace SignalDesk.Api.Endpoints;

public static partial class IdentityEndpoints
{
    private static async Task<IResult> InviteUser(
        InviteUserRequest request, IApplicationDbContext db, ITenantContext tenantContext,
        [FromServices] ILogger logger, [FromServices] Microsoft.Extensions.Options.IOptions<SmtpEmailOptions> emailOptions,
        [FromServices] IEmailSender email, HttpContext context, CancellationToken ct)
    {
        if (!tenantContext.OrganizationId.HasValue) return Results.Unauthorized();
        ValidateAccount(null, null, request.FullName, request.Email, "InvitePasswordNotSet12!", requireOrganization: false);
        if (request.Role is not (UserRole.SupportAgent or UserRole.SupportManager or UserRole.OrganizationAdmin or UserRole.Customer))
            return Results.BadRequest(new { detail = "The selected role is not supported." });
        var emailAddress = NormalizeEmail(request.Email);
        if (await db.Users.AnyAsync(user => user.Email == emailAddress, ct))
            throw new ConflictException("A user with that email already exists in this organization.");
        if ((request.Role == UserRole.Customer) != request.CustomerId.HasValue ||
            (request.CustomerId.HasValue && !await db.Customers.AnyAsync(customer => customer.Id == request.CustomerId && customer.Email == emailAddress, ct)))
            return Results.BadRequest(new { detail = "Customer invitations must use the email address on the linked customer record." });

        var user = new User
        {
            OrganizationId = tenantContext.OrganizationId.Value,
            CustomerId = request.CustomerId,
            Email = emailAddress,
            FullName = request.FullName.Trim(),
            Role = request.Role,
            Status = "Invited"
        };
        user.PasswordHash = "InvitationPending";
        db.Users.Add(user);
        db.AuditLogs.Add(CreateAudit(user.OrganizationId, ParseUserId(context), "UserInvited", "User", user.Id.ToString(), new { user.Email, role = user.Role.ToString() }, context));
        await db.SaveChangesAsync(ct);
        var token = await IssueAccountTokenAsync(db, user, "Invite", TimeSpan.FromHours(48), ct);
        try
        {
            var link = $"{emailOptions.Value.PublicWebUrl.TrimEnd('/')}/accept-invite?token={Uri.EscapeDataString(token)}";
            await email.SendAsync(user.Email, "You are invited to SignalDesk", $"Set your password within 48 hours to activate your account:\n\n{link}", ct);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Net.Mail.SmtpException)
        {
            logger.LogError(ex, "Unable to send invitation for user {UserId}.", user.Id);
            return Results.Problem("The account was created, but email delivery failed. Configure SMTP and issue a new invitation.", statusCode: StatusCodes.Status503ServiceUnavailable);
        }
        return Results.Accepted($"/api/v1/organization/users/{user.Id}", new { user.Id, user.Email, user.FullName, user.Role, user.Status });
    }

    private static async Task<IResult> ResendInvite(
        Guid userId, IApplicationDbContext db, [FromServices] ILogger logger,
        [FromServices] Microsoft.Extensions.Options.IOptions<SmtpEmailOptions> emailOptions, [FromServices] IEmailSender email, CancellationToken ct)
    {
        var user = await db.Users.SingleOrDefaultAsync(candidate => candidate.Id == userId && candidate.Status == "Invited", ct);
        if (user is null) return Results.NotFound();
        foreach (var old in await db.AccountActionTokens.Where(token => token.UserId == user.Id && token.Purpose == "Invite" && token.UsedAt == null).ToListAsync(ct))
            old.UsedAt = DateTimeOffset.UtcNow;
        var token = await IssueAccountTokenAsync(db, user, "Invite", TimeSpan.FromHours(48), ct);
        var link = $"{emailOptions.Value.PublicWebUrl.TrimEnd('/')}/accept-invite?token={Uri.EscapeDataString(token)}";
        try { await email.SendAsync(user.Email, "You are invited to SignalDesk", $"Set your password within 48 hours to activate your account:\n\n{link}", ct); }
        catch (Exception ex) when (ex is InvalidOperationException or System.Net.Mail.SmtpException)
        {
            logger.LogError(ex, "Unable to resend invitation for user {UserId}.", user.Id);
            return Results.Problem("Email delivery failed. Verify SMTP configuration and try again.", statusCode: StatusCodes.Status503ServiceUnavailable);
        }
        return Results.NoContent();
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
        if (!Enum.IsDefined(request.Role) || (request.Role == UserRole.Customer) != request.CustomerId.HasValue)
            throw new ValidationException(new[]
            {
                new FluentValidation.Results.ValidationFailure(nameof(request.Role), "Customer accounts must be linked to one customer record; support accounts cannot be linked to customers.")
            });

        var email = NormalizeEmail(request.Email);
        if (await db.Users.AnyAsync(u => u.Email == email, cancellationToken))
            throw new ConflictException("A user with that email already exists in this organization.");

        if (request.CustomerId.HasValue && !await db.Customers.AnyAsync(customer => customer.Id == request.CustomerId && customer.Email == email, cancellationToken))
            throw new ValidationException(new[] { new FluentValidation.Results.ValidationFailure(nameof(request.CustomerId), "The selected customer must have the same email address.") });

        var user = new User
        {
            OrganizationId = tenantContext.OrganizationId.Value,
            Email = email,
            FullName = request.FullName.Trim(),
            Role = request.Role,
            CustomerId = request.CustomerId,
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
}
