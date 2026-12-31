using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailFlow.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class UpdateUserEmailIndexForScopedIdentities : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UX_AspNetUsers_StoreId_NormalizedEmail",
                table: "AspNetUsers");

            migrationBuilder.CreateIndex(
                name: "UX_AspNetUsers_StoreId_Category_NormalizedEmail",
                table: "AspNetUsers",
                columns: new[] { "StoreId", "IdentityCategory", "NormalizedEmail" },
                unique: true,
                filter: "[StoreId] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UX_AspNetUsers_StoreId_Category_NormalizedEmail",
                table: "AspNetUsers");

            migrationBuilder.CreateIndex(
                name: "UX_AspNetUsers_StoreId_NormalizedEmail",
                table: "AspNetUsers",
                columns: new[] { "StoreId", "NormalizedEmail" },
                unique: true,
                filter: "[StoreId] IS NOT NULL");
        }
    }
}
