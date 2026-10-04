using System.Net.Mail;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Security.Cryptography;
using System.Text;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SignalDesk.Api.Security;
using SignalDesk.Application.Common.Exceptions;
using SignalDesk.Application.Common.Interfaces;
using SignalDesk.Application.Common.Models;
using SignalDesk.Application.Features.Users.DTOs;
using SignalDesk.Application.Features.Users.Queries;
using SignalDesk.Infrastructure.Email;
using SignalDesk.Infrastructure.Persistence;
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

        var session = await CreateAuthResponseAsync(user, tokenService, db, context, cancellationToken);
        return Results.Created($"/api/v1/organizations/{organization.Id}", session);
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
        var subjectKey = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(email)));
        var lockoutWindow = DateTimeOffset.UtcNow.AddMinutes(-15);
        var lastSuccess = await db.AuditLogs.AsNoTracking()
            .Where(log => log.Action == "LoginSucceeded" && log.ResourceType == "User" && log.ResourceId == subjectKey)
            .OrderByDescending(log => log.Timestamp)
            .Select(log => (DateTimeOffset?)log.Timestamp)
            .FirstOrDefaultAsync(cancellationToken);
        var lockoutSince = lastSuccess > lockoutWindow ? lastSuccess.Value : lockoutWindow;
        var recentFailures = await db.AuditLogs.CountAsync(log =>
            log.Action == "LoginFailed" && log.ResourceType == "User" && log.ResourceId == subjectKey && log.Timestamp >= lockoutSince,
            cancellationToken);
        if (recentFailures >= 5)
        {
            db.AuditLogs.Add(CreateAudit(organization.Id, null, "LoginLockedOut", "User", subjectKey,
                new { windowMinutes = 15, threshold = 5 }, context));
            await db.SaveChangesAsync(cancellationToken);
            return Results.Unauthorized();
        }

        var user = await db.Users.SingleOrDefaultAsync(
            u => u.Email == email,
            cancellationToken);

        var verification = user is null
            ? PasswordVerificationResult.Failed
            : passwordHasher.VerifyHashedPassword(user, user.PasswordHash, request.Password);

        var mfaValid = user is null || !user.MfaEnabled || VerifyMfaCode(user, request.MfaCode, context.RequestServices.GetRequiredService<IDataProtectionProvider>());
        if (user is null || user.Status != "Active" || organization.Status != "Active" || verification == PasswordVerificationResult.Failed || !mfaValid)
        {
            db.AuditLogs.Add(CreateAudit(
                organization.Id,
                null,
                "LoginFailed",
                "User",
                subjectKey,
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
            subjectKey,
            new { user.Role },
            context));
        await db.SaveChangesAsync(cancellationToken);

        return Results.Ok(await CreateAuthResponseAsync(user, tokenService, db, context, cancellationToken));
    }

    private static async Task<IResult> SetupMfa(HttpContext context, IApplicationDbContext db, [FromServices] IDataProtectionProvider protection, CancellationToken ct)
    {
        var user = await CurrentUser(context, db, ct);
        if (user is null) return Results.Unauthorized();
        if (user.MfaEnabled) return Results.Conflict(new { detail = "MFA is already enabled. Verify a code to disable it before enrolling a new device." });
        var secret = Base32Encode(RandomNumberGenerator.GetBytes(20));
        user.ProtectedMfaSecret = protection.CreateProtector("SignalDesk.Mfa.v1").Protect(secret);
        await db.SaveChangesAsync(ct);
        var issuer = Uri.EscapeDataString("SignalDesk");
        var label = Uri.EscapeDataString($"SignalDesk:{user.Email}");
        var uri = $"otpauth://totp/{label}?secret={secret}&issuer={issuer}&algorithm=SHA1&digits=6&period=30";
        return Results.Ok(new { secret, otpauthUri = uri, issuer = "SignalDesk" });
    }

    private static async Task<IResult> ConfirmMfa(MfaCodeRequest request, HttpContext context, IApplicationDbContext db, [FromServices] IDataProtectionProvider protection, CancellationToken ct)
    {
        var user = await CurrentUser(context, db, ct);
        if (user is null) return Results.Unauthorized();
        if (user.MfaEnabled || !VerifyMfaCode(user, request.Code, protection)) return Results.BadRequest(new { detail = "The authentication code is invalid or MFA is already enabled." });
        user.MfaEnabled = true;
        await db.SaveChangesAsync(ct);
        db.AuditLogs.Add(CreateAudit(user.OrganizationId, user.Id, "MfaEnabled", "User", user.Id.ToString(), new { method = "TOTP" }, context));
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    private static async Task<IResult> DisableMfa(MfaCodeRequest request, HttpContext context, IApplicationDbContext db, [FromServices] IDataProtectionProvider protection, CancellationToken ct)
    {
        var user = await CurrentUser(context, db, ct);
        if (user is null) return Results.Unauthorized();
        if (!user.MfaEnabled || !VerifyMfaCode(user, request.Code, protection)) return Results.BadRequest(new { detail = "The authentication code is invalid." });
        user.MfaEnabled = false;
        user.ProtectedMfaSecret = null;
        db.AuditLogs.Add(CreateAudit(user.OrganizationId, user.Id, "MfaDisabled", "User", user.Id.ToString(), new { method = "TOTP" }, context));
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    private static async Task<User?> CurrentUser(HttpContext context, IApplicationDbContext db, CancellationToken ct)
    {
        var id = ParseUserId(context);
        return id.HasValue ? await db.Users.SingleOrDefaultAsync(user => user.Id == id, ct) : null;
    }

    private static bool VerifyMfaCode(User user, string? suppliedCode, IDataProtectionProvider protection)
    {
        if (string.IsNullOrWhiteSpace(suppliedCode) || suppliedCode.Length != 6 || user.ProtectedMfaSecret is null) return false;
        try
        {
            var secret = protection.CreateProtector("SignalDesk.Mfa.v1").Unprotect(user.ProtectedMfaSecret);
            var key = Base32Decode(secret);
            var counter = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 30;
            for (var offset = -1; offset <= 1; offset++)
            {
                var expected = Totp(key, counter + offset);
                if (CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(expected), Encoding.ASCII.GetBytes(suppliedCode))) return true;
            }
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException) { return false; }
        return false;
    }

    private static string Totp(byte[] key, long counter)
    {
        Span<byte> value = stackalloc byte[8];
        System.Buffers.Binary.BinaryPrimitives.WriteInt64BigEndian(value, counter);
        var hash = HMACSHA1.HashData(key, value);
        var offset = hash[^1] & 0x0f;
        var number = ((hash[offset] & 0x7f) << 24) | (hash[offset + 1] << 16) | (hash[offset + 2] << 8) | hash[offset + 3];
        return (number % 1_000_000).ToString("D6", System.Globalization.CultureInfo.InvariantCulture);
    }

    private static string Base32Encode(byte[] bytes)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var result = new StringBuilder();
        var buffer = 0; var bits = 0;
        foreach (var item in bytes)
        {
            buffer = (buffer << 8) | item; bits += 8;
            while (bits >= 5) { result.Append(alphabet[(buffer >> (bits - 5)) & 31]); bits -= 5; }
        }
        if (bits > 0) result.Append(alphabet[(buffer << (5 - bits)) & 31]);
        return result.ToString();
    }

    private static byte[] Base32Decode(string value)
    {
        var clean = value.TrimEnd('=').ToUpperInvariant();
        var bytes = new List<byte>(); var buffer = 0; var bits = 0;
        foreach (var character in clean)
        {
            const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
            var index = alphabet.IndexOf(character);
            if (index < 0) throw new FormatException("Invalid base32 secret.");
            buffer = (buffer << 5) | index; bits += 5;
            if (bits >= 8) { bytes.Add((byte)(buffer >> (bits - 8))); bits -= 8; }
        }
        return bytes.ToArray();
    }

    private static async Task<IResult> ForgotPassword(
        ForgotPasswordRequest request, IApplicationDbContext db, ITenantContext tenantContext,
        [FromServices] IEmailSender email, [FromServices] Microsoft.Extensions.Options.IOptions<SmtpEmailOptions> emailOptions,
        [FromServices] ILogger logger, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.OrganizationSlug) || !IsValidEmail(request.Email))
            return Results.Accepted(value: new { message = "If the account exists, a password reset email has been sent." });
        var organization = await db.Organizations.SingleOrDefaultAsync(
            item => item.Slug == request.OrganizationSlug.Trim().ToLowerInvariant(), ct);
        if (organization is null) return Results.Accepted(value: new { message = "If the account exists, a password reset email has been sent." });
        tenantContext.SetTenant(organization.Id);
        var emailAddress = NormalizeEmail(request.Email);
        var user = await db.Users.SingleOrDefaultAsync(item => item.Email == emailAddress && item.Status == "Active", ct);
        if (user is null) return Results.Accepted(value: new { message = "If the account exists, a password reset email has been sent." });

        foreach (var previous in await db.AccountActionTokens.Where(token => token.UserId == user.Id && token.Purpose == "PasswordReset" && token.UsedAt == null).ToListAsync(ct))
            previous.UsedAt = DateTimeOffset.UtcNow;
        var token = await IssueAccountTokenAsync(db, user, "PasswordReset", TimeSpan.FromMinutes(30), ct);
        try
        {
            var link = $"{emailOptions.Value.PublicWebUrl.TrimEnd('/')}/reset-password?token={Uri.EscapeDataString(token)}";
            await email.SendAsync(user.Email, "Reset your SignalDesk password", $"Use this one-time link within 30 minutes to reset your password:\n\n{link}\n\nIf you did not request this, ignore this message.", ct);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Net.Mail.SmtpException)
        {
            logger.LogError(ex, "Unable to send a password-reset email for organization {OrganizationId}.", organization.Id);
        }
        return Results.Accepted(value: new { message = "If the account exists, a password reset email has been sent." });
    }

    private static async Task<IResult> SetPassword(
        SetPasswordRequest request, IApplicationDbContext db,
        ITenantContext tenantContext, IPasswordHasher<User> passwordHasher, HttpContext context,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Token) || string.IsNullOrEmpty(request.Password) || request.Password.Length is < 12 or > 128)
            return Results.BadRequest(new { detail = "A valid token and a password between 12 and 128 characters are required." });
        var hash = HashAccountToken(request.Token);
        var action = await db.AccountActionTokens.IgnoreQueryFilters()
            .SingleOrDefaultAsync(token => token.TokenHash == hash, ct);
        if (action is null || action.UsedAt.HasValue || action.ExpiresAt <= DateTimeOffset.UtcNow)
            return Results.BadRequest(new { detail = "This password link is invalid or expired." });
        tenantContext.SetTenant(action.OrganizationId);
        var user = await db.Users.SingleOrDefaultAsync(candidate => candidate.Id == action.UserId, ct);
        var invite = action.Purpose == "Invite";
        if (user is null || (invite ? user.Status != "Invited" : action.Purpose != "PasswordReset" || user.Status != "Active"))
            return Results.BadRequest(new { detail = "This password link is invalid or expired." });

        user.PasswordHash = passwordHasher.HashPassword(user, request.Password);
        if (invite) user.Status = "Active";
        action.UsedAt = DateTimeOffset.UtcNow;
        foreach (var other in await db.AccountActionTokens.Where(token => token.UserId == user.Id && token.Purpose == action.Purpose && token.UsedAt == null).ToListAsync(ct))
            other.UsedAt = DateTimeOffset.UtcNow;
        foreach (var refreshToken in await db.RefreshTokens.Where(token => token.UserId == user.Id && token.RevokedAt == null).ToListAsync(ct))
        {
            refreshToken.RevokedAt = DateTimeOffset.UtcNow;
            refreshToken.RevokedByIp = ClientIp(context);
        }
        db.AuditLogs.Add(CreateAudit(user.OrganizationId, user.Id, invite ? "InvitationAccepted" : "PasswordReset", "User", user.Id.ToString(), new { }, context));
        await db.SaveChangesAsync(ct);
        ClearSessionCookies(context);
        return Results.NoContent();
    }

    private static async Task<string> IssueAccountTokenAsync(IApplicationDbContext db, User user, string purpose, TimeSpan lifetime, CancellationToken ct)
    {
        var raw = CreateRefreshToken();
        db.AccountActionTokens.Add(new AccountActionToken
        {
            OrganizationId = user.OrganizationId,
            UserId = user.Id,
            Purpose = purpose,
            TokenHash = HashAccountToken(raw),
            ExpiresAt = DateTimeOffset.UtcNow.Add(lifetime)
        });
        await db.SaveChangesAsync(ct);
        return raw;
    }

    private static string HashAccountToken(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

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

    private static async Task<AuthResponse> CreateAuthResponseAsync(
        User user,
        IAccessTokenService tokenService,
        IApplicationDbContext db,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var issued = tokenService.Issue(user);
        var refreshValue = CreateRefreshToken();
        var refreshHash = HashRefreshToken(refreshValue);
        db.RefreshTokens.Add(new RefreshToken
        {
            OrganizationId = user.OrganizationId,
            UserId = user.Id,
            TokenHash = refreshHash,
            ExpiresAt = DateTimeOffset.UtcNow.AddDays(30),
            CreatedByIp = ClientIp(context)
        });
        await db.SaveChangesAsync(cancellationToken);
        SetSessionCookies(context, issued.Token, issued.ExpiresAt, refreshValue, DateTimeOffset.UtcNow.AddDays(30));
        return new AuthResponse(issued.ExpiresAt,
            new UserSummary(user.Id, user.OrganizationId, user.Email, user.FullName, user.Role, user.Status));
    }

    private static async Task<IResult> Refresh(
        HttpContext context,
        IApplicationDbContext db,
        ITenantContext tenantContext,
        IAccessTokenService tokenService,
        CancellationToken cancellationToken)
    {
        var presented = context.Request.Cookies[RefreshCookieName];
        if (string.IsNullOrWhiteSpace(presented)) return Results.Unauthorized();
        var hash = HashRefreshToken(presented);
        var stored = await db.RefreshTokens.IgnoreQueryFilters()
            .FirstOrDefaultAsync(token => token.TokenHash == hash, cancellationToken);
        if (stored is null || stored.ExpiresAt <= DateTimeOffset.UtcNow)
        {
            ClearSessionCookies(context);
            return Results.Unauthorized();
        }

        tenantContext.SetTenant(stored.OrganizationId);
        if (stored.RevokedAt.HasValue)
        {
            var active = await db.RefreshTokens.Where(token => token.UserId == stored.UserId && token.RevokedAt == null).ToListAsync(cancellationToken);
            foreach (var token in active)
            {
                token.RevokedAt = DateTimeOffset.UtcNow;
                token.RevokedByIp = ClientIp(context);
            }
            db.AuditLogs.Add(CreateAudit(stored.OrganizationId, stored.UserId, "RefreshTokenReuseDetected", "Session", stored.Id.ToString(), new { outcome = "revoked_all_sessions" }, context));
            await db.SaveChangesAsync(cancellationToken);
            ClearSessionCookies(context);
            return Results.Unauthorized();
        }

        var replacement = CreateRefreshToken();
        var replacementHash = HashRefreshToken(replacement);
        var refreshExpiry = DateTimeOffset.UtcNow.AddDays(30);
        stored.RevokedAt = DateTimeOffset.UtcNow;
        stored.RevokedByIp = ClientIp(context);
        stored.ReplacedByTokenHash = replacementHash;
        db.RefreshTokens.Add(new RefreshToken
        {
            OrganizationId = stored.OrganizationId,
            UserId = stored.UserId,
            TokenHash = replacementHash,
            ExpiresAt = refreshExpiry,
            CreatedByIp = ClientIp(context)
        });
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            ClearSessionCookies(context);
            return Results.Unauthorized();
        }

        var user = await db.Users.FirstOrDefaultAsync(candidate => candidate.Id == stored.UserId, cancellationToken);
        if (user is null || user.Status != "Active")
        {
            ClearSessionCookies(context);
            return Results.Unauthorized();
        }
        var issued = tokenService.Issue(user);
        SetSessionCookies(context, issued.Token, issued.ExpiresAt, replacement, refreshExpiry);
        return Results.Ok(new { expiresAt = issued.ExpiresAt });
    }

    private static async Task<IResult> Logout(
        HttpContext context,
        IApplicationDbContext db,
        CancellationToken cancellationToken)
    {
        var presented = context.Request.Cookies[RefreshCookieName];
        if (!string.IsNullOrWhiteSpace(presented))
        {
            var token = await db.RefreshTokens.IgnoreQueryFilters()
                .FirstOrDefaultAsync(candidate => candidate.TokenHash == HashRefreshToken(presented), cancellationToken);
            if (token is not null && token.RevokedAt is null)
            {
                token.RevokedAt = DateTimeOffset.UtcNow;
                token.RevokedByIp = ClientIp(context);
                var tenant = context.RequestServices.GetRequiredService<ITenantContext>();
                tenant.SetTenant(token.OrganizationId);
                await db.SaveChangesAsync(cancellationToken);
            }
        }
        ClearSessionCookies(context);
        return Results.NoContent();
    }

    private static async Task<IResult> LogoutAll(
        HttpContext context,
        IApplicationDbContext db,
        ITenantContext tenantContext,
        CancellationToken cancellationToken)
    {
        var userId = ParseUserId(context);
        if (!userId.HasValue || !tenantContext.OrganizationId.HasValue) return Results.Unauthorized();
        var active = await db.RefreshTokens.Where(token => token.UserId == userId && token.RevokedAt == null).ToListAsync(cancellationToken);
        foreach (var token in active)
        {
            token.RevokedAt = DateTimeOffset.UtcNow;
            token.RevokedByIp = ClientIp(context);
        }
        db.AuditLogs.Add(CreateAudit(tenantContext.OrganizationId.Value, userId, "AllSessionsRevoked", "User", userId.Value.ToString(), new { sessionCount = active.Count }, context));
        await db.SaveChangesAsync(cancellationToken);
        ClearSessionCookies(context);
        return Results.NoContent();
    }

    private const string AccessCookieName = "sd_access";
    private const string RefreshCookieName = "sd_refresh";

    private static string CreateRefreshToken() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(48))
        .TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static string HashRefreshToken(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    private static string ClientIp(HttpContext context) => context.Connection.RemoteIpAddress?.ToString() ?? "unknown";

    private static void SetSessionCookies(HttpContext context, string accessToken, DateTimeOffset accessExpiry, string refreshToken, DateTimeOffset refreshExpiry)
    {
        var secure = !context.RequestServices.GetRequiredService<IWebHostEnvironment>().IsDevelopment();
        context.Response.Cookies.Append(AccessCookieName, accessToken, new CookieOptions
        {
            HttpOnly = true, Secure = secure, SameSite = SameSiteMode.Lax, Path = "/", Expires = accessExpiry
        });
        context.Response.Cookies.Append(RefreshCookieName, refreshToken, new CookieOptions
        {
            HttpOnly = true, Secure = secure, SameSite = SameSiteMode.Lax, Path = "/api/v1/auth", Expires = refreshExpiry
        });
    }

    private static void ClearSessionCookies(HttpContext context)
    {
        var secure = !context.RequestServices.GetRequiredService<IWebHostEnvironment>().IsDevelopment();
        context.Response.Cookies.Delete(AccessCookieName, new CookieOptions { HttpOnly = true, Secure = secure, SameSite = SameSiteMode.Lax, Path = "/" });
        context.Response.Cookies.Delete(RefreshCookieName, new CookieOptions { HttpOnly = true, Secure = secure, SameSite = SameSiteMode.Lax, Path = "/api/v1/auth" });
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
