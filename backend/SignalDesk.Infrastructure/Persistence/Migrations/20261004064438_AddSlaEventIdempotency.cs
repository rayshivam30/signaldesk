using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SignalDesk.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSlaEventIdempotency : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ticket_events_OrganizationId",
                table: "ticket_events");

            migrationBuilder.AddColumn<string>(
                name: "IdempotencyKey",
                table: "ticket_events",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_ticket_events_OrganizationId_TicketId_IdempotencyKey",
                table: "ticket_events",
                columns: new[] { "OrganizationId", "TicketId", "IdempotencyKey" },
                unique: true,
                filter: "\"IdempotencyKey\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ticket_events_OrganizationId_TicketId_IdempotencyKey",
                table: "ticket_events");

            migrationBuilder.DropColumn(
                name: "IdempotencyKey",
                table: "ticket_events");

            migrationBuilder.CreateIndex(
                name: "IX_ticket_events_OrganizationId",
                table: "ticket_events",
                column: "OrganizationId");
        }
    }
}
