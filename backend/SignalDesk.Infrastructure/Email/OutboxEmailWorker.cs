using System.Text.Json;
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

        var messages = await db.OutboxMessages
            .IgnoreQueryFilters()
            .Where(m => m.EventType == "TicketReplyEmailRequested" && m.Status == "Pending" && m.RetryCount < MaxRetries)
            .OrderBy(m => m.CreatedAt)
            .Take(BatchSize)
            .ToListAsync(cancellationToken);

        if (messages.Count == 0) return;

        foreach (var message in messages)
        {
            try
            {
                var payload = JsonSerializer.Deserialize<TicketReplyEmailPayload>(message.PayloadJson);
                if (payload is null || string.IsNullOrWhiteSpace(payload.RecipientEmail))
                {
                    message.Status = "Failed";
                    message.ErrorMessage = "Invalid or empty email payload";
                    continue;
                }

                var emailSubject = $"New reply on SignalDesk ticket #{payload.TicketNumber}";
                var emailBody = $"There is a new reply on '{payload.Subject}':\n\n{payload.Body}\n\nSign in to your customer portal to respond.";

                await emailSender.SendAsync(payload.RecipientEmail, emailSubject, emailBody, cancellationToken);

                message.Status = "Processed";
                message.ProcessedAt = DateTimeOffset.UtcNow;
                message.ErrorMessage = null;
                _logger.LogInformation("Successfully sent reply email for outbox message {MessageId} to {Recipient}",
                    message.Id, payload.RecipientEmail);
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

        await db.SaveChangesAsync(cancellationToken);
    }

    private sealed record TicketReplyEmailPayload(
        Guid TicketId,
        long TicketNumber,
        string Subject,
        string RecipientEmail,
        string Body);
}
