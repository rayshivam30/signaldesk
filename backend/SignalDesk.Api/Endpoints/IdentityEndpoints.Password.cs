using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SignalDesk.Application.Common.Interfaces;
using SignalDesk.Domain.Entities;
using SignalDesk.Infrastructure.Email;

namespace SignalDesk.Api.Endpoints;

public static partial class IdentityEndpoints
{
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
}
