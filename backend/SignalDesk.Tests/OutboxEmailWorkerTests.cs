using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using SignalDesk.Application.Common.Interfaces;
using SignalDesk.Domain.Entities;
using SignalDesk.Infrastructure.Email;
using SignalDesk.Infrastructure.Persistence;

namespace SignalDesk.Tests;

public sealed class OutboxEmailWorkerTests
{
    [Fact]
    public void ReplyMail_PreservesRecipientBodyAndDeepLink()
    {
        var ticketId = Guid.NewGuid();
        var json = JsonSerializer.Serialize(new { ticketId, ticketNumber = 41, recipientEmail = "pat@example.test", subject = "Question", body = "Answer" });
        var mail = OutboxEmailWorker.BuildTicketReplyEmail(json, "https://desk.example.test/");
        Assert.Equal("pat@example.test", mail.Recipient);
        Assert.Contains("#41", mail.Subject);
        Assert.Contains("Answer", mail.Body);
        Assert.Contains($"/portal?ticket={ticketId}", mail.Body);
    }

    [Fact]
    public async Task AccountEmail_IsDecryptedSentAndMarkedProcessed()
    {
        var organizationId = Guid.NewGuid();
        var tenant = new TenantContext();
        tenant.SetTenant(organizationId);
        var provider = new EphemeralDataProtectionProvider();
        var sent = new RecordingEmailSender();
        var databaseName = Guid.NewGuid().ToString("N");
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<ITenantContext>(tenant);
        services.AddSingleton<IEmailSender>(sent);
        services.AddSingleton<IDataProtectionProvider>(provider);
        services.AddDbContext<ApplicationDbContext>(options => options.UseInMemoryDatabase(databaseName));
        await using var root = services.BuildServiceProvider();

        var outboxId = Guid.NewGuid();
        var protectedJson = provider.CreateProtector("SignalDesk.AccountEmailOutbox.v1")
            .Protect(JsonSerializer.Serialize(new QueuedAccountEmail("agent@example.test", "Invitation", "One-time link")));
        await using (var scope = root.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            db.OutboxMessages.Add(new OutboxMessage
            {
                Id = outboxId,
                OrganizationId = organizationId,
                EventType = "AccountEmailRequested",
                AggregateType = "User",
                AggregateId = Guid.NewGuid().ToString(),
                CorrelationId = Guid.NewGuid().ToString("N"),
                PayloadJson = JsonSerializer.Serialize(protectedJson)
            });
            await db.SaveChangesAsync();
        }

        var worker = new OutboxEmailWorker(root.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<OutboxEmailWorker>.Instance);
        await worker.ProcessPendingEmailsAsync(CancellationToken.None);

        Assert.Equal("agent@example.test", sent.Recipient);
        Assert.Equal("Invitation", sent.Subject);
        Assert.Equal("One-time link", sent.Body);
        await using var verifyScope = root.CreateAsyncScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var processed = await verifyDb.OutboxMessages.IgnoreQueryFilters().SingleAsync(message => message.Id == outboxId);
        Assert.Equal("Processed", processed.Status);
        Assert.NotNull(processed.ProcessedAt);
    }

    private sealed class RecordingEmailSender : IEmailSender
    {
        public string? Recipient { get; private set; }
        public string? Subject { get; private set; }
        public string? Body { get; private set; }

        public Task SendAsync(string recipient, string subject, string body, CancellationToken cancellationToken = default)
        {
            Recipient = recipient;
            Subject = subject;
            Body = body;
            return Task.CompletedTask;
        }
    }

    private sealed record QueuedAccountEmail(string RecipientEmail, string Subject, string Body);
}
