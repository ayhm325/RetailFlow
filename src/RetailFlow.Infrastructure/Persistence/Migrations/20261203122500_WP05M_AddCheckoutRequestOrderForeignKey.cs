using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailFlow.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class WP05M_AddCheckoutRequestOrderForeignKey : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_CheckoutRequests_StoreId_OrderId",
                table: "CheckoutRequests",
                columns: new[] { "StoreId", "OrderId" });

            migrationBuilder.AddForeignKey(
                name: "FK_CheckoutRequests_Orders_StoreId_OrderId",
                table: "CheckoutRequests",
                columns: new[] { "StoreId", "OrderId" },
                principalTable: "Orders",
                principalColumns: new[] { "StoreId", "Id" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_CheckoutRequests_Orders_StoreId_OrderId",
                table: "CheckoutRequests");

            migrationBuilder.DropIndex(
                name: "IX_CheckoutRequests_StoreId_OrderId",
                table: "CheckoutRequests");
        }
    }
}
