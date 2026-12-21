using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailFlow.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCartAddOperationCreatedAtUtc : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CreatedAtUtc",
                table: "CartAddOperations",
                type: "datetimeoffset(3)",
                precision: 3,
                nullable: false,
                defaultValueSql: "CAST(TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00') AS datetimeoffset(3))");

            migrationBuilder.CreateIndex(
                name: "IX_CartAddOperations_CreatedAtUtc",
                table: "CartAddOperations",
                column: "CreatedAtUtc");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_CartAddOperations_CreatedAtUtc",
                table: "CartAddOperations");

            migrationBuilder.DropColumn(
                name: "CreatedAtUtc",
                table: "CartAddOperations");
        }
    }
}
