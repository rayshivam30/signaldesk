using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SignalDesk.Application.Common.Interfaces;
using SignalDesk.Application.Features.Tickets.Commands;
using SignalDesk.Domain.Enums;

namespace SignalDesk.Api.Endpoints;

public static partial class InboundEmailEndpoints
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static void MapInboundEmailEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/v1/inbound/email", Receive)
            .AllowAnonymous()
            .RequireRateLimiting("email-inbound")
            .WithTags("Email")
            .WithSummary("Accept a signed inbound-email provider webhook");
    }

    private static async Task<IResult> Receive(
        HttpContext context,
        IConfiguration configuration,
        IApplicationDbContext db,
        ITenantContext tenant,
        IMediator mediator,
        CancellationToken ct)
    {
        var secret = configuration["Email:Inbound:SharedSecret"];
        if (string.IsNullOrWhiteSpace(secret) || Encoding.UTF8.GetByteCount(secret) < 32)
            return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
        if (!long.TryParse(context.Request.ContentLength?.ToString(), out var length) || length is <= 0 or > 1_000_000)
            return Results.BadRequest();

        using var reader = new StreamReader(context.Request.Body, Encoding.UTF8, leaveOpen: true);
        var raw = await reader.ReadToEndAsync(ct);
        var supplied = context.Request.Headers["X-SignalDesk-Signature"].FirstOrDefault() ?? string.Empty;
        var expected = Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(raw))).ToLowerInvariant();
        if (!CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(supplied.Trim().ToLowerInvariant()), Encoding.ASCII.GetBytes(expected)))
            return Results.Unauthorized();

        InboundEmailRequest? request;
        try { request = JsonSerializer.Deserialize<InboundEmailRequest>(raw, JsonOptions); }
        catch (JsonException) { return Results.BadRequest(); }
        if (request is null || string.IsNullOrWhiteSpace(request.OrganizationSlug) ||
            !MailAddress.TryCreate(request.From, out var from) || string.IsNullOrWhiteSpace(request.Body) || request.Body.Length > 50_000)
            return Results.BadRequest();
        var idempotencyKey = context.Request.Headers["Idempotency-Key"].FirstOrDefault()?.Trim();
        if (string.IsNullOrWhiteSpace(idempotencyKey) || idempotencyKey.Length > 200)
            return Results.BadRequest(new { title = "A valid Idempotency-Key header is required." });

        var organization = await db.Organizations.SingleOrDefaultAsync(
            item => item.Slug == request.OrganizationSlug.Trim().ToLowerInvariant() && item.Status == "Active", ct);
        if (organization is null) return Results.Accepted();
        tenant.SetTenant(organization.Id);
        var sender = from.Address.Trim().ToLowerInvariant();
        var customer = await db.Customers.SingleOrDefaultAsync(item => item.Email == sender, ct);
        if (customer is null) return Results.Accepted();

        var match = TicketNumberRegex().Match(request.Subject ?? string.Empty);
        if (match.Success && long.TryParse(match.Groups[1].Value, out var ticketNumber))
        {
            var ticketId = await db.Tickets.Where(item => item.TicketNumber == ticketNumber && item.CustomerId == customer.Id)
                .Select(item => (Guid?)item.Id).SingleOrDefaultAsync(ct);
            if (!ticketId.HasValue) return Results.Accepted();
            await mediator.Send(new AddTicketMessageCommand(ticketId.Value, null, "Customer", MessageType.CustomerMessage, true, request.Body,
                $"inbound:{idempotencyKey}"), ct);
            return Results.Accepted();
        }

        await mediator.Send(new CreateTicketCommand(customer.Id,
            string.IsNullOrWhiteSpace(request.Subject) ? "Email support request" : request.Subject.Trim()[..Math.Min(request.Subject.Trim().Length, 300)],
            request.Body, TicketPriority.Medium, $"inbound:{idempotencyKey}"), ct);
        return Results.Accepted();
    }

    [GeneratedRegex(@"(?:#|SD-)(\d+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TicketNumberRegex();
}

public sealed record InboundEmailRequest(string OrganizationSlug, string From, string? Subject, string Body);
