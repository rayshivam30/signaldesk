using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SignalDesk.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddInboundEmailIdempotency : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ticket_messages_OrganizationId",
                table: "ticket_messages");

            migrationBuilder.AddColumn<string>(
                name: "IdempotencyKey",
                table: "ticket_messages",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "IdempotencyRequestHash",
                table: "ticket_messages",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_ticket_messages_OrganizationId_TicketId_IdempotencyKey",
                table: "ticket_messages",
                columns: new[] { "OrganizationId", "TicketId", "IdempotencyKey" },
                unique: true,
                filter: "\"IdempotencyKey\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ticket_messages_OrganizationId_TicketId_IdempotencyKey",
                table: "ticket_messages");

            migrationBuilder.DropColumn(
                name: "IdempotencyKey",
                table: "ticket_messages");

            migrationBuilder.DropColumn(
                name: "IdempotencyRequestHash",
                table: "ticket_messages");

            migrationBuilder.CreateIndex(
                name: "IX_ticket_messages_OrganizationId",
                table: "ticket_messages",
                column: "OrganizationId");
        }
    }
}
