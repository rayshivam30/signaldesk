using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SignalDesk.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAutoCloseAndAiRunUniqueness : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "ParentTicketId",
                table: "tickets",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EventId",
                table: "ai_runs",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_tickets_OrganizationId_ParentTicketId",
                table: "tickets",
                columns: new[] { "OrganizationId", "ParentTicketId" });

            migrationBuilder.CreateIndex(
                name: "IX_tickets_ParentTicketId",
                table: "tickets",
                column: "ParentTicketId");

            migrationBuilder.CreateIndex(
                name: "IX_ai_runs_OrganizationId_EventId",
                table: "ai_runs",
                columns: new[] { "OrganizationId", "EventId" },
                unique: true,
                filter: "\"EventId\" IS NOT NULL");

            migrationBuilder.AddForeignKey(
                name: "FK_tickets_tickets_ParentTicketId",
                table: "tickets",
                column: "ParentTicketId",
                principalTable: "tickets",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_tickets_tickets_ParentTicketId",
                table: "tickets");

            migrationBuilder.DropIndex(
                name: "IX_tickets_OrganizationId_ParentTicketId",
                table: "tickets");

            migrationBuilder.DropIndex(
                name: "IX_tickets_ParentTicketId",
                table: "tickets");

            migrationBuilder.DropIndex(
                name: "IX_ai_runs_OrganizationId_EventId",
                table: "ai_runs");

            migrationBuilder.DropColumn(
                name: "ParentTicketId",
                table: "tickets");

            migrationBuilder.DropColumn(
                name: "EventId",
                table: "ai_runs");
        }
    }
}
