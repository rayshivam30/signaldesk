using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SignalDesk.Application.Common.Interfaces;
using SignalDesk.Domain.Entities;
using SignalDesk.Infrastructure.Persistence;

namespace SignalDesk.Infrastructure.Email;

public sealed class OutboxEmailWorker : BackgroundService
{
    private const int MaxRetries = 5;
    private const int BatchSize = 20;
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(3);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<OutboxEmailWorker> _logger;

    public OutboxEmailWorker(IServiceScopeFactory scopeFactory, ILogger<OutboxEmailWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("Outbox email notification worker started.");

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ProcessPendingEmailsAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected error in OutboxEmailWorker loop; retrying on next cycle.");
            }

            await Task.Delay(PollInterval, stoppingToken);
        }

        _logger.LogInformation("Outbox email notification worker stopped.");
    }

    internal async Task ProcessPendingEmailsAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var emailSender = scope.ServiceProvider.GetRequiredService<IEmailSender>();
        var protection = scope.ServiceProvider.GetRequiredService<IDataProtectionProvider>();
        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(cancellationToken)
            : null;

        var pendingQuery = db.OutboxMessages
            .IgnoreQueryFilters()
            .Where(m => (m.EventType == "TicketReplyEmailRequested" || m.EventType == "AccountEmailRequested") &&
                        m.Status == "Pending" && m.RetryCount < MaxRetries);
        List<OutboxMessage> messages;
        if (transaction is not null)
        {
            var lockedIds = await db.Database.SqlQuery<Guid>($"""
                SELECT "Id" AS "Value" FROM outbox_messages
                WHERE "EventType" IN ('TicketReplyEmailRequested', 'AccountEmailRequested')
                  AND "Status" = 'Pending'
                  AND "RetryCount" < {MaxRetries}
                ORDER BY "CreatedAt"
                LIMIT {BatchSize}
                FOR UPDATE SKIP LOCKED
                """).ToListAsync(cancellationToken);
            messages = await pendingQuery.Where(message => lockedIds.Contains(message.Id))
                .ToListAsync(cancellationToken);
        }
        else
        {
            messages = await pendingQuery.OrderBy(message => message.CreatedAt)
                .Take(BatchSize).ToListAsync(cancellationToken);
        }

        if (messages.Count == 0) return;

        foreach (var message in messages)
        {
            try
            {
                var (recipient, subject, body) = message.EventType switch
                {
                    "TicketReplyEmailRequested" => BuildTicketReplyEmail(message.PayloadJson),
                    "AccountEmailRequested" => BuildAccountEmail(message.PayloadJson, protection),
                    _ => (null, null, null)
                };
                if (string.IsNullOrWhiteSpace(recipient) || string.IsNullOrWhiteSpace(subject) || string.IsNullOrWhiteSpace(body))
                {
                    message.Status = "Failed";
                    message.ErrorMessage = "Invalid or empty email payload";
                    continue;
                }

                await emailSender.SendAsync(recipient, subject, body, cancellationToken);

                message.Status = "Processed";
                message.ProcessedAt = DateTimeOffset.UtcNow;
                message.ErrorMessage = null;
                _logger.LogInformation("Successfully sent reply email for outbox message {MessageId} to {Recipient}",
                    message.Id, recipient);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                message.RetryCount++;
                message.ErrorMessage = ex.Message;
                if (message.RetryCount >= MaxRetries)
                {
                    message.Status = "Failed";
                    _logger.LogError(ex, "Outbox email message {MessageId} failed permanently after {MaxRetries} retries.",
                        message.Id, MaxRetries);
                }
                else
                {
                    _logger.LogWarning(ex, "Outbox email message {MessageId} failed (attempt {RetryCount}/{MaxRetries}); will retry.",
                        message.Id, message.RetryCount, MaxRetries);
                }
            }
        }

        await db.SaveOutboxChangesAsync(cancellationToken);
        if (transaction is not null)
            await transaction.CommitAsync(cancellationToken);
    }

    private sealed record TicketReplyEmailPayload(
        Guid TicketId,
        long TicketNumber,
        string Subject,
        string RecipientEmail,
        string Body);

    private static (string? Recipient, string? Subject, string? Body) BuildTicketReplyEmail(string payloadJson)
    {
        var payload = JsonSerializer.Deserialize<TicketReplyEmailPayload>(payloadJson);
        return payload is null
            ? (null, null, null)
            : (payload.RecipientEmail,
                $"New reply on SignalDesk ticket #{payload.TicketNumber}",
                $"There is a new reply on '{payload.Subject}':\n\n{payload.Body}\n\nSign in to your customer portal to respond.");
    }

    private sealed record AccountEmailPayload(string RecipientEmail, string Subject, string Body);

    private static (string? Recipient, string? Subject, string? Body) BuildAccountEmail(
        string payloadJson, IDataProtectionProvider protection)
    {
        var protectedPayload = JsonSerializer.Deserialize<string>(payloadJson);
        if (string.IsNullOrWhiteSpace(protectedPayload)) return (null, null, null);
        var json = protection.CreateProtector("SignalDesk.AccountEmailOutbox.v1").Unprotect(protectedPayload);
        var payload = JsonSerializer.Deserialize<AccountEmailPayload>(json);
        return payload is null
            ? (null, null, null)
            : (payload.RecipientEmail, payload.Subject, payload.Body);
    }
}
