using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailFlow.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class WP03_AddSessionAndUserForeignKeys : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_SessionTickets_StoreId",
                table: "SessionTickets",
                column: "StoreId");

            migrationBuilder.CreateIndex(
                name: "IX_SessionTickets_UserId",
                table: "SessionTickets",
                column: "UserId");

            migrationBuilder.AddForeignKey(
                name: "FK_AspNetUsers_Stores_StoreId",
                table: "AspNetUsers",
                column: "StoreId",
                principalTable: "Stores",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_SessionTickets_AspNetUsers_UserId",
                table: "SessionTickets",
                column: "UserId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_SessionTickets_Stores_StoreId",
                table: "SessionTickets",
                column: "StoreId",
                principalTable: "Stores",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_AspNetUsers_Stores_StoreId",
                table: "AspNetUsers");

            migrationBuilder.DropForeignKey(
                name: "FK_SessionTickets_AspNetUsers_UserId",
                table: "SessionTickets");

            migrationBuilder.DropForeignKey(
                name: "FK_SessionTickets_Stores_StoreId",
                table: "SessionTickets");

            migrationBuilder.DropIndex(
                name: "IX_SessionTickets_StoreId",
                table: "SessionTickets");

            migrationBuilder.DropIndex(
                name: "IX_SessionTickets_UserId",
                table: "SessionTickets");
        }
    }
}
