using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailFlow.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCompanyProfileAndPortalIsolation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "MerchantAccountId",
                table: "SessionTickets",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LogoUrl",
                table: "MerchantAccounts",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Slug",
                table: "MerchantAccounts",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "");

            // Ensure any pre-existing MerchantAccounts receive a unique deterministic Slug before creating the unique index.
            migrationBuilder.Sql(
                "UPDATE [dbo].[MerchantAccounts] SET [Slug] = CONCAT(N'company-', LOWER(SUBSTRING(REPLACE(CONVERT(nvarchar(36), [Id]), N'-', N''), 1, 12))) WHERE [Slug] = N'';");

            migrationBuilder.AddColumn<short>(
                name: "IdentityCategory",
                table: "AspNetUsers",
                type: "smallint",
                nullable: false,
                defaultValue: (short)1);

            migrationBuilder.CreateIndex(
                name: "IX_SessionTickets_MerchantAccountId",
                table: "SessionTickets",
                column: "MerchantAccountId");

            migrationBuilder.CreateIndex(
                name: "UX_MerchantAccounts_Slug",
                table: "MerchantAccounts",
                column: "Slug",
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_AspNetUsers_IdentityCategory",
                table: "AspNetUsers",
                sql: "[IdentityCategory] IN (1, 2, 3, 4, 5)");

            migrationBuilder.AddForeignKey(
                name: "FK_SessionTickets_MerchantAccounts_MerchantAccountId",
                table: "SessionTickets",
                column: "MerchantAccountId",
                principalTable: "MerchantAccounts",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_SessionTickets_MerchantAccounts_MerchantAccountId",
                table: "SessionTickets");

            migrationBuilder.DropIndex(
                name: "IX_SessionTickets_MerchantAccountId",
                table: "SessionTickets");

            migrationBuilder.DropIndex(
                name: "UX_MerchantAccounts_Slug",
                table: "MerchantAccounts");

            migrationBuilder.DropCheckConstraint(
                name: "CK_AspNetUsers_IdentityCategory",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "MerchantAccountId",
                table: "SessionTickets");

            migrationBuilder.DropColumn(
                name: "LogoUrl",
                table: "MerchantAccounts");

            migrationBuilder.DropColumn(
                name: "Slug",
                table: "MerchantAccounts");

            migrationBuilder.DropColumn(
                name: "IdentityCategory",
                table: "AspNetUsers");
        }
    }
}
