using System.Security.Claims;
using SignalDesk.Api.Security;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using SignalDesk.Application.Common.Interfaces;
using SignalDesk.Domain.Entities;
using SignalDesk.Infrastructure.Persistence;

namespace SignalDesk.Api.Endpoints;

public static class TicketAttachmentEndpoints
{
    private const long MaxSize = 10 * 1024 * 1024;
    private static readonly IReadOnlyDictionary<string, string> AllowedTypes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        [".pdf"] = "application/pdf", [".png"] = "image/png", [".jpg"] = "image/jpeg", [".jpeg"] = "image/jpeg", [".txt"] = "text/plain"
    };

    public static void MapTicketAttachmentEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/tickets/{ticketId:guid}/attachments").WithTags("Ticket attachments")
            .RequireAuthorization("SupportStaff");
        var portal = app.MapGroup("/api/v1/portal/tickets/{ticketId:guid}/attachments")
            .RequireAuthorization("CustomerPortal")
            .AddEndpointFilter(async (invocation, next) =>
            {
                var context = invocation.HttpContext;
                var db = context.RequestServices.GetRequiredService<IApplicationDbContext>();
                var customer = await CustomerPortalEndpoints.CustomerId(context, db, context.RequestAborted);
                var id = Guid.Parse(context.Request.RouteValues["ticketId"]!.ToString()!);
                if (customer == null || !await db.Tickets.AnyAsync(t => t.Id == id && t.CustomerId == customer &&
                    t.Status != SignalDesk.Domain.Enums.TicketStatus.Closed, context.RequestAborted))
                    return Results.NotFound();
                return await next(invocation);
            });
        portal.MapPost("/", UploadAsync);
        group.MapGet("/", ListAsync);
        group.MapPost("/", UploadAsync).WithSummary("Upload a tenant-scoped ticket attachment (10 MiB maximum)");
        group.MapGet("/{attachmentId:guid}", DownloadAsync);
    }

    private static async Task<IResult> ListAsync(Guid ticketId, IApplicationDbContext db, CancellationToken ct)
    {
        if (!await db.Tickets.AnyAsync(ticket => ticket.Id == ticketId, ct)) return Results.NotFound();
        var files = await db.TicketAttachments.AsNoTracking().Where(file => file.TicketId == ticketId)
            .OrderBy(file => file.CreatedAt)
            .Select(file => new AttachmentDto(file.Id, file.OriginalFileName, file.ContentType, file.SizeBytes, file.CreatedAt))
            .ToListAsync(ct);
        return Results.Ok(files);
    }

    private static async Task<IResult> UploadAsync(
        Guid ticketId,
        HttpContext context,
        ApplicationDbContext db,
        ITenantContext tenant,
        IWebHostEnvironment environment,
        IConfiguration configuration,
        CancellationToken ct)
    {
        if (!tenant.OrganizationId.HasValue) return Results.Unauthorized();
        var allowedOrigins = configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
        if (context.Request.Headers.Origin.Count > 0 && !allowedOrigins.Contains(context.Request.Headers.Origin.ToString(), StringComparer.OrdinalIgnoreCase))
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        if (!await db.Tickets.AnyAsync(ticket => ticket.Id == ticketId, ct)) return Results.NotFound();
        if (!context.Request.HasFormContentType) return Results.BadRequest(new { title = "Send the upload as multipart/form-data." });
        var form = await context.Request.ReadFormAsync(ct);
        var file = form.Files.GetFile("file");
        if (file is null || file.Length == 0) return Results.BadRequest(new { title = "Choose a non-empty file." });
        if (file.Length > MaxSize) return Results.BadRequest(new { title = "Attachments must be 10 MiB or smaller." });

        var fileName = Path.GetFileName(file.FileName.Replace('\\', '/')).Trim();
        if (fileName.Length > 255 || fileName.Any(char.IsControl)) return Results.BadRequest(new { title = "The file name is invalid." });
        var extension = Path.GetExtension(fileName);
        if (!AllowedTypes.TryGetValue(extension, out var contentType) || !string.Equals(file.ContentType, contentType, StringComparison.OrdinalIgnoreCase))
            return Results.BadRequest(new { title = "Allowed attachment types are PDF, PNG, JPEG, and plain text." });

        await using var memory = new MemoryStream((int)file.Length);
        await file.CopyToAsync(memory, ct);
        var bytes = memory.ToArray();
        if (!HasValidSignature(extension, bytes)) return Results.BadRequest(new { title = "The file contents do not match its declared type." });

        var scanner = configuration["Attachments:ScannerHost"];
        if (!string.IsNullOrWhiteSpace(scanner))
        {
            try
            {
                if (!await AttachmentScanner.IsCleanAsync(bytes, scanner, configuration.GetValue("Attachments:ScannerPort", 3310), ct))
                    return Results.BadRequest(new { title = "The file did not pass malware scanning." });
            }
            catch (Exception ex) when (!ct.IsCancellationRequested && ex is IOException or System.Net.Sockets.SocketException or OperationCanceledException)
            {
                return Results.Problem("File scanning is temporarily unavailable.", statusCode: 503);
            }
        }
        else if (!environment.IsDevelopment())
            return Results.Problem("Configure attachment scanning before accepting files.", statusCode: 503);

        var id = Guid.NewGuid();
        var relativePath = Path.Combine(tenant.OrganizationId.Value.ToString("N"), ticketId.ToString("N"), id.ToString("N"));
        var root = Path.GetFullPath(configuration["Attachments:RootPath"] ?? Path.Combine(environment.ContentRootPath, "data", "attachments"));
        var path = Path.GetFullPath(Path.Combine(root, relativePath));
        if (!path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) return Results.BadRequest();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllBytesAsync(path, bytes, ct);

        var userIdText = context.User.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? context.User.FindFirst("sub")?.Value;
        var attachment = new TicketAttachment
        {
            Id = id,
            OrganizationId = tenant.OrganizationId.Value,
            TicketId = ticketId,
            UploadedByUserId = Guid.TryParse(userIdText, out var userId) ? userId : null,
            OriginalFileName = fileName,
            StorageKey = relativePath,
            ContentType = contentType,
            SizeBytes = bytes.LongLength,
            Sha256 = Convert.ToHexString(SHA256.HashData(bytes))
        };
        db.TicketAttachments.Add(attachment);
        try { await db.SaveChangesAsync(ct); }
        catch { File.Delete(path); throw; }
        return Results.Created($"/api/v1/tickets/{ticketId}/attachments/{id}",
            new AttachmentDto(id, fileName, contentType, bytes.LongLength, attachment.CreatedAt));
    }

    private static async Task<IResult> DownloadAsync(
        Guid ticketId,
        Guid attachmentId,
        ApplicationDbContext db,
        IWebHostEnvironment environment,
        IConfiguration configuration,
        CancellationToken ct)
    {
        var file = await db.TicketAttachments.AsNoTracking()
            .FirstOrDefaultAsync(item => item.Id == attachmentId && item.TicketId == ticketId, ct);
        if (file is null) return Results.NotFound();
        var root = Path.GetFullPath(configuration["Attachments:RootPath"] ?? Path.Combine(environment.ContentRootPath, "data", "attachments"));
        var path = Path.GetFullPath(Path.Combine(root, file.StorageKey));
        if (!path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || !File.Exists(path))
            return Results.NotFound();
        var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
        return Results.File(stream, file.ContentType, file.OriginalFileName, enableRangeProcessing: false);
    }

    private static bool IsPlainText(byte[] bytes)
    {
        if (bytes.Contains((byte)0)) return false;
        try { return new System.Text.UTF8Encoding(false, true).GetCharCount(bytes) > 0; }
        catch (System.Text.DecoderFallbackException) { return false; }
    }

    private static bool HasValidSignature(string extension, byte[] bytes) => extension.ToLowerInvariant() switch
    {
        ".pdf" => bytes.Length >= 5 && bytes.AsSpan(0, 5).SequenceEqual("%PDF-"u8),
        ".png" => bytes.Length >= 8 && bytes.AsSpan(0, 8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }),
        ".jpg" or ".jpeg" => bytes.Length >= 3 && bytes[0] == 0xff && bytes[1] == 0xd8 && bytes[2] == 0xff,
        ".txt" => IsPlainText(bytes),
        _ => false
    };
}

public sealed record AttachmentDto(Guid Id, string FileName, string ContentType, long SizeBytes, DateTimeOffset CreatedAt);
