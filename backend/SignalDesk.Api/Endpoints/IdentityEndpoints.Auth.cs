using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SignalDesk.Api.Security;
using SignalDesk.Application.Common.Exceptions;
using SignalDesk.Application.Common.Interfaces;
using SignalDesk.Domain.Entities;
using SignalDesk.Domain.Enums;

namespace SignalDesk.Api.Endpoints;

public static partial class IdentityEndpoints
{
    private const string AccessCookieName = "sd_access";
    private const string RefreshCookieName = "sd_refresh";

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
        [Microsoft.AspNetCore.Mvc.FromServices] ILoginLockoutService lockoutService,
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

        // Fast Redis lockout check without DB table scans
        if (await lockoutService.IsLockedOutAsync(organization.Id, subjectKey, cancellationToken))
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

        var mfaValid = user is null || !user.MfaEnabled || VerifyMfaCode(user, request.MfaCode, context.RequestServices.GetRequiredService<Microsoft.AspNetCore.DataProtection.IDataProtectionProvider>());
        if (user is null || user.Status != "Active" || organization.Status != "Active" || verification == PasswordVerificationResult.Failed || !mfaValid)
        {
            var attempts = await lockoutService.RecordFailedAttemptAsync(organization.Id, subjectKey, cancellationToken);
            db.AuditLogs.Add(CreateAudit(
                organization.Id,
                null,
                attempts >= 5 ? "LoginLockedOut" : "LoginFailed",
                "User",
                subjectKey,
                new { outcome = "failed", attemptCount = attempts },
                context));
            await db.SaveChangesAsync(cancellationToken);
            return Results.Unauthorized();
        }

        // Reset lockout failures on successful login
        await lockoutService.ResetAttemptsAsync(organization.Id, subjectKey, cancellationToken);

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

    private static string CreateRefreshToken() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(48))
        .TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static string HashRefreshToken(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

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
}
