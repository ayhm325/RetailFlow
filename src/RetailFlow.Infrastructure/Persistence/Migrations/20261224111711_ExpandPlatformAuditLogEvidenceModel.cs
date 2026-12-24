using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailFlow.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ExpandPlatformAuditLogEvidenceModel : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Outcome",
                table: "PlatformAuditLogs",
                type: "nvarchar(24)",
                maxLength: 24,
                nullable: false,
                defaultValue: "Succeeded");

            migrationBuilder.AddColumn<string>(
                name: "TargetId",
                table: "PlatformAuditLogs",
                type: "nvarchar(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TargetType",
                table: "PlatformAuditLogs",
                type: "nvarchar(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_PlatformAuditLogs_ActorEmail",
                table: "PlatformAuditLogs",
                column: "ActorEmail");

            migrationBuilder.CreateIndex(
                name: "IX_PlatformAuditLogs_TargetType_TargetId",
                table: "PlatformAuditLogs",
                columns: new[] { "TargetType", "TargetId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_PlatformAuditLogs_ActorEmail",
                table: "PlatformAuditLogs");

            migrationBuilder.DropIndex(
                name: "IX_PlatformAuditLogs_TargetType_TargetId",
                table: "PlatformAuditLogs");

            migrationBuilder.DropColumn(
                name: "Outcome",
                table: "PlatformAuditLogs");

            migrationBuilder.DropColumn(
                name: "TargetId",
                table: "PlatformAuditLogs");

            migrationBuilder.DropColumn(
                name: "TargetType",
                table: "PlatformAuditLogs");
        }
    }
}
