using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SignalDesk.Application.Common.Interfaces;
using SignalDesk.Domain.Entities;

namespace SignalDesk.Api.Endpoints;

public static partial class IdentityEndpoints
{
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
        BinaryPrimitives.WriteInt64BigEndian(value, counter);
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
}
