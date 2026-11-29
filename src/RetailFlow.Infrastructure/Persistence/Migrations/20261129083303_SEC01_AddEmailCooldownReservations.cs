using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailFlow.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SEC01_AddEmailCooldownReservations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "EmailCooldownReservations",
                columns: table => new
                {
                    Scope = table.Column<byte>(type: "tinyint", nullable: false),
                    Purpose = table.Column<byte>(type: "tinyint", nullable: false),
                    KeyHash = table.Column<byte[]>(type: "binary(32)", nullable: false),
                    NextAllowedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset(3)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EmailCooldownReservations", x => new { x.Scope, x.Purpose, x.KeyHash });
                    table.CheckConstraint("CK_EmailCooldownReservations_Purpose", "[Purpose] IN (1, 2)");
                    table.CheckConstraint("CK_EmailCooldownReservations_Scope", "[Scope] IN (1, 2)");
                });

            migrationBuilder.CreateIndex(
                name: "IX_EmailCooldownReservations_NextAllowedAtUtc",
                table: "EmailCooldownReservations",
                column: "NextAllowedAtUtc");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "EmailCooldownReservations");
        }
    }
}
