using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SignalDesk.Application.Common.Interfaces;
using SignalDesk.Domain.Entities;
using SignalDesk.Domain.Enums;

namespace SignalDesk.Infrastructure.Persistence;

/// <summary>
/// Seeds a demo "Acme Support" organization with agents, customers,
/// tickets in every status, and a published knowledge article.
/// Safe to call on every startup — a no-op when the demo org already exists.
/// </summary>
public static class DemoDataSeeder
{
    // Stable IDs so repeated runs always produce the same rows.
    private static readonly Guid OrgId           = Guid.Parse("a0000000-0000-0000-0000-000000000001");
    private static readonly Guid AdminUserId     = Guid.Parse("a0000000-0000-0000-0000-000000000011");
    private static readonly Guid ManagerUserId   = Guid.Parse("a0000000-0000-0000-0000-000000000012");
    private static readonly Guid Agent1Id        = Guid.Parse("a0000000-0000-0000-0000-000000000013");
    private static readonly Guid Agent2Id        = Guid.Parse("a0000000-0000-0000-0000-000000000014");
    private static readonly Guid TeamId          = Guid.Parse("a0000000-0000-0000-0000-000000000021");
    private static readonly Guid Customer1Id     = Guid.Parse("a0000000-0000-0000-0000-000000000031");
    private static readonly Guid Customer2Id     = Guid.Parse("a0000000-0000-0000-0000-000000000032");
    private static readonly Guid Customer3Id     = Guid.Parse("a0000000-0000-0000-0000-000000000033");
    private static readonly Guid ArticleId       = Guid.Parse("a0000000-0000-0000-0000-000000000041");

    /// <summary>
    /// Demo password for all seeded accounts: <c>Demo@SignalDesk1!</c>
    /// </summary>
    public const string DemoPassword = "Demo@SignalDesk1!";

    public static async Task SeedAsync(ApplicationDbContext db, ITenantContext tenantContext, ILogger logger, CancellationToken ct = default)
    {
        // Fast exit — org already seeded
        if (await db.Organizations.AnyAsync(o => o.Id == OrgId, ct))
        {
            logger.LogDebug("Demo data already present, skipping seed.");
            return;
        }

        logger.LogInformation("Seeding demo data for organization '{Slug}'…", "acme-support");

        // Activate tenant context so the write-guard in ApplicationDbContext passes
        tenantContext.SetTenant(OrgId);

        var now = DateTimeOffset.UtcNow;

        // ── Organization ──────────────────────────────────────────────────────
        var org = new Organization
        {
            Id        = OrgId,
            Name      = "Acme Support",
            Slug      = "acme-support",
            Status    = "Active",
            CreatedAt = now,
            UpdatedAt = now,
        };
        db.Organizations.Add(org);

        // ── Team ─────────────────────────────────────────────────────────────
        var team = new Team
        {
            Id             = TeamId,
            OrganizationId = OrgId,
            Name           = "Tier-1 Support",
            Description    = "Front-line support team for general inquiries.",
            CreatedAt      = now,
            UpdatedAt      = now,
        };
        db.Teams.Add(team);

        // ── Users ─────────────────────────────────────────────────────────────
        var hasher = new PasswordHasher<User>();

        var admin = new User
        {
            Id             = AdminUserId,
            OrganizationId = OrgId,
            Email          = "admin@acme-support.demo",
            FullName       = "Alex Admin",
            Role           = UserRole.OrganizationAdmin,
            Status         = "Active",
            CreatedAt      = now,
            UpdatedAt      = now,
        };
        admin.PasswordHash = hasher.HashPassword(admin, DemoPassword);

        var manager = new User
        {
            Id             = ManagerUserId,
            OrganizationId = OrgId,
            Email          = "manager@acme-support.demo",
            FullName       = "Morgan Manager",
            Role           = UserRole.SupportManager,
            Status         = "Active",
            TeamId         = TeamId,
            CreatedAt      = now,
            UpdatedAt      = now,
        };
        manager.PasswordHash = hasher.HashPassword(manager, DemoPassword);

        var agent1 = new User
        {
            Id             = Agent1Id,
            OrganizationId = OrgId,
            Email          = "sam@acme-support.demo",
            FullName       = "Sam Agent",
            Role           = UserRole.SupportAgent,
            Status         = "Active",
            TeamId         = TeamId,
            CreatedAt      = now,
            UpdatedAt      = now,
        };
        agent1.PasswordHash = hasher.HashPassword(agent1, DemoPassword);

        var agent2 = new User
        {
            Id             = Agent2Id,
            OrganizationId = OrgId,
            Email          = "riley@acme-support.demo",
            FullName       = "Riley Agent",
            Role           = UserRole.SupportAgent,
            Status         = "Active",
            TeamId         = TeamId,
            CreatedAt      = now,
            UpdatedAt      = now,
        };
        agent2.PasswordHash = hasher.HashPassword(agent2, DemoPassword);

        db.Users.AddRange(admin, manager, agent1, agent2);

        // ── Customers ────────────────────────────────────────────────────────
        var customers = new[]
        {
            new Customer
            {
                Id             = Customer1Id,
                OrganizationId = OrgId,
                Name           = "Casey Customer",
                Email          = "casey@globex.demo",
                Company        = "Globex Corp",
                Tier           = "Enterprise",
                CreatedAt      = now,
                UpdatedAt      = now,
            },
            new Customer
            {
                Id             = Customer2Id,
                OrganizationId = OrgId,
                Name           = "Jordan Smith",
                Email          = "jordan@initech.demo",
                Company        = "Initech",
                Tier           = "Premium",
                CreatedAt      = now.AddDays(-30),
                UpdatedAt      = now.AddDays(-30),
            },
            new Customer
            {
                Id             = Customer3Id,
                OrganizationId = OrgId,
                Name           = "Taylor Brown",
                Email          = "taylor@smallco.demo",
                Company        = "SmallCo",
                Tier           = "Standard",
                CreatedAt      = now.AddDays(-60),
                UpdatedAt      = now.AddDays(-60),
            },
        };
        db.Customers.AddRange(customers);

        // ── Tickets (one per interesting status) ─────────────────────────────
        var ticketDefs = new[]
        {
            new
            {
                Id          = Guid.Parse("b0000000-0000-0000-0000-000000000001"),
                Number      = 1L,
                Customer    = Customer1Id,
                Subject     = "Cannot log in — password reset loop",
                Description = "I reset my password three times but the portal keeps sending me back to the login page. " +
                              "Browser: Chrome 128 on macOS. I cleared cookies and tried incognito, same result.",
                Status      = TicketStatus.Open,
                Priority    = TicketPriority.Urgent,
                Agent       = (Guid?)null,
                Offset      = 0,
            },
            new
            {
                Id          = Guid.Parse("b0000000-0000-0000-0000-000000000002"),
                Number      = 2L,
                Customer    = Customer2Id,
                Subject     = "Billing statement shows wrong amount",
                Description = "My invoice for October shows $850 but the agreed contract price is $750/month. " +
                              "Please correct this and issue a credit note.",
                Status      = TicketStatus.Assigned,
                Priority    = TicketPriority.High,
                Agent       = (Guid?)Agent1Id,
                Offset      = -1,
            },
            new
            {
                Id          = Guid.Parse("b0000000-0000-0000-0000-000000000003"),
                Number      = 3L,
                Customer    = Customer1Id,
                Subject     = "API rate limit errors in production",
                Description = "Since the deploy last Thursday our integration receives HTTP 429 from your API. " +
                              "We are sending ~400 req/min, well within the documented limit of 1000/min.",
                Status      = TicketStatus.InProgress,
                Priority    = TicketPriority.High,
                Agent       = (Guid?)Agent1Id,
                Offset      = -2,
            },
            new
            {
                Id          = Guid.Parse("b0000000-0000-0000-0000-000000000004"),
                Number      = 4L,
                Customer    = Customer3Id,
                Subject     = "Export to CSV not working",
                Description = "When I click Export → CSV on the reports page nothing happens. The spinner appears " +
                              "for 2 seconds then disappears with no file downloaded and no error message.",
                Status      = TicketStatus.WaitingForCustomer,
                Priority    = TicketPriority.Medium,
                Agent       = (Guid?)Agent2Id,
                Offset      = -3,
            },
            new
            {
                Id          = Guid.Parse("b0000000-0000-0000-0000-000000000005"),
                Number      = 5L,
                Customer    = Customer2Id,
                Subject     = "Dashboard data not updating in real time",
                Description = "Metrics on the main dashboard appear frozen. Refreshing the page fixes it temporarily " +
                              "but the live graph stops updating after about five minutes.",
                Status      = TicketStatus.Escalated,
                Priority    = TicketPriority.Urgent,
                Agent       = (Guid?)Agent2Id,
                Offset      = -4,
            },
            new
            {
                Id          = Guid.Parse("b0000000-0000-0000-0000-000000000006"),
                Number      = 6L,
                Customer    = Customer3Id,
                Subject     = "Request for additional user licences",
                Description = "We'd like to add 5 more seats to our account. Please confirm pricing and lead time.",
                Status      = TicketStatus.Resolved,
                Priority    = TicketPriority.Low,
                Agent       = (Guid?)Agent1Id,
                Offset      = -7,
            },
            new
            {
                Id          = Guid.Parse("b0000000-0000-0000-0000-000000000007"),
                Number      = 7L,
                Customer    = Customer1Id,
                Subject     = "Onboarding documentation request",
                Description = "Can you share the onboarding guide for new admin users? We have three new hires starting next Monday.",
                Status      = TicketStatus.Closed,
                Priority    = TicketPriority.Low,
                Agent       = (Guid?)Agent2Id,
                Offset      = -14,
            },
        };

        var tickets = new List<Ticket>();
        foreach (var def in ticketDefs)
        {
            var created = now.AddDays(def.Offset).AddMinutes(-30);
            var ticket = new Ticket
            {
                Id              = def.Id,
                OrganizationId  = OrgId,
                TicketNumber    = def.Number,
                CustomerId      = def.Customer,
                AssignedAgentId = def.Agent,
                AssignedTeamId  = def.Agent.HasValue ? TeamId : null,
                Subject         = def.Subject,
                Description     = def.Description,
                Status          = def.Status,
                Priority        = def.Priority,
                Version         = 0,
                CreatedAt       = created,
                UpdatedAt       = created,
            };

            // Set SLA deadlines for tickets with agents
            if (def.Agent.HasValue)
            {
                ticket.FirstResponseDeadline = created.AddHours(4);
                ticket.ResolutionDeadline    = created.AddHours(48);
            }

            if (def.Status is TicketStatus.InProgress or TicketStatus.WaitingForCustomer
                           or TicketStatus.Escalated or TicketStatus.Resolved or TicketStatus.Closed)
            {
                ticket.FirstRespondedAt = created.AddMinutes(15);
            }

            if (def.Status is TicketStatus.Resolved or TicketStatus.Closed)
            {
                ticket.ResolvedAt  = created.AddHours(4);
                ticket.UpdatedAt   = ticket.ResolvedAt.Value;
            }

            tickets.Add(ticket);
        }
        db.Tickets.AddRange(tickets);

        // ── Ticket messages ───────────────────────────────────────────────────
        // Add an agent reply to the InProgress ticket so the timeline isn't empty.
        var inProgressTicket = tickets.First(t => t.Status == TicketStatus.InProgress);
        db.TicketMessages.Add(new TicketMessage
        {
            Id              = Guid.Parse("c0000000-0000-0000-0000-000000000001"),
            OrganizationId  = OrgId,
            TicketId        = inProgressTicket.Id,
            SenderUserId    = Agent1Id,
            SenderType      = "Agent",
            MessageType     = MessageType.AgentReply,
            IsCustomerVisible = true,
            Body            = "Hi, I'm looking into the rate limit errors now. " +
                              "Could you share the exact endpoint URL and a sample request header so I can check our throttling logs? " +
                              "I'll update you within the hour.",
            CreatedAt       = inProgressTicket.CreatedAt.AddMinutes(20),
        });

        // Internal note on the Escalated ticket
        var escalatedTicket = tickets.First(t => t.Status == TicketStatus.Escalated);
        db.TicketMessages.Add(new TicketMessage
        {
            Id              = Guid.Parse("c0000000-0000-0000-0000-000000000002"),
            OrganizationId  = OrgId,
            TicketId        = escalatedTicket.Id,
            SenderUserId    = Agent2Id,
            SenderType      = "Agent",
            MessageType     = MessageType.InternalNote,
            IsCustomerVisible = false,
            Body            = "Escalating to Tier-2. SignalR connection pool is exhausted in the EU-WEST region. " +
                              "Infrastructure team has been paged.",
            CreatedAt       = escalatedTicket.CreatedAt.AddMinutes(45),
        });

        // ── Knowledge article ─────────────────────────────────────────────────
        db.KnowledgeArticles.Add(new KnowledgeArticle
        {
            Id             = ArticleId,
            OrganizationId = OrgId,
            Title          = "How to reset your password",
            Category       = "Account & Access",
            Status         = "Published",
            Version        = 1,
            PublishedAt    = now.AddDays(-30),
            PublishedByUserId = AdminUserId,
            Content        = """
# How to reset your password

If you cannot log in, follow these steps to reset your password.

## Step 1 — Go to the login page

Navigate to your support portal and click **Forgot password?** below the Sign in button.

## Step 2 — Enter your email address

Type the email address linked to your account and click **Send reset link**.
You should receive an email within 2 minutes.

## Step 3 — Follow the link in the email

Open the email from `noreply@acme-support.demo` and click **Reset my password**.
The link is valid for 30 minutes.

## Step 4 — Choose a new password

Enter a new password of at least 12 characters and confirm it. Click **Save**.

## Troubleshooting

- **The reset email did not arrive.** Check your spam folder and verify the address is correct.
- **The link has expired.** Start over from Step 1.
- **Still locked out?** Contact your administrator or open a support ticket.
""",
            CreatedAt      = now.AddDays(-30),
            UpdatedAt      = now.AddDays(-30),
        });

        await db.SaveChangesAsync(ct);

        logger.LogInformation(
            "Demo seed complete. Org: acme-support | " +
            "Logins: admin@acme-support.demo, sam@acme-support.demo | " +
            "Password: {Password}",
            DemoPassword);
    }
}
