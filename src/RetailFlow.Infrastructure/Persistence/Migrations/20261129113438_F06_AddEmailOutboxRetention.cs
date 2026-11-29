using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailFlow.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class F06_AddEmailOutboxRetention : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "TerminalAtUtc",
                table: "EmailOutboxMessages",
                type: "datetimeoffset(3)",
                nullable: true);

            migrationBuilder.Sql("""
                DECLARE @MigrationNow datetimeoffset(3) = CAST(TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00') AS datetimeoffset(3));

                UPDATE dbo.EmailOutboxMessages
                SET TerminalAtUtc = COALESCE(CompletedAtUtc, CreatedAtUtc)
                WHERE Status = 3;

                UPDATE dbo.EmailOutboxMessages
                SET TerminalAtUtc = COALESCE(DeadLetteredAtUtc, CreatedAtUtc)
                WHERE Status = 5;

                UPDATE dbo.EmailOutboxMessages
                SET TerminalAtUtc = @MigrationNow
                WHERE Status = 4;

                UPDATE dbo.EmailOutboxMessages
                SET TerminalAtUtc = NULL
                WHERE Status IN (1, 2);
                """);

            migrationBuilder.CreateIndex(
                name: "IX_EmailOutboxMessages_Status_TerminalAtUtc_Id",
                table: "EmailOutboxMessages",
                columns: new[] { "Status", "TerminalAtUtc", "Id" },
                filter: "[Status] IN (3, 4, 5) AND [TerminalAtUtc] IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_EmailOutboxMessages_TerminalAtUtc",
                table: "EmailOutboxMessages",
                sql: "(([Status] IN (1, 2) AND [TerminalAtUtc] IS NULL) OR ([Status] IN (3, 4, 5) AND [TerminalAtUtc] IS NOT NULL))");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_EmailOutboxMessages_Status_TerminalAtUtc_Id",
                table: "EmailOutboxMessages");

            migrationBuilder.DropCheckConstraint(
                name: "CK_EmailOutboxMessages_TerminalAtUtc",
                table: "EmailOutboxMessages");

            migrationBuilder.DropColumn(
                name: "TerminalAtUtc",
                table: "EmailOutboxMessages");
        }
    }
}
