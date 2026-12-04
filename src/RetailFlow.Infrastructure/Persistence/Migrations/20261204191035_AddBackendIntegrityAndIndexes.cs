using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailFlow.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddBackendIntegrityAndIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<byte[]>(
                name: "RowVersion",
                table: "StoreSettings",
                type: "rowversion",
                rowVersion: true,
                nullable: false,
                defaultValue: new byte[0]);

            migrationBuilder.AddColumn<byte[]>(
                name: "RowVersion",
                table: "Stores",
                type: "rowversion",
                rowVersion: true,
                nullable: false,
                defaultValue: new byte[0]);

            migrationBuilder.AddColumn<byte[]>(
                name: "RowVersion",
                table: "Products",
                type: "rowversion",
                rowVersion: true,
                nullable: false,
                defaultValue: new byte[0]);

            migrationBuilder.AlterColumn<string>(
                name: "DeliveryZoneName",
                table: "Orders",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(120)",
                oldMaxLength: 120,
                oldNullable: true);

            migrationBuilder.AddColumn<byte[]>(
                name: "RowVersion",
                table: "DeliveryZones",
                type: "rowversion",
                rowVersion: true,
                nullable: false,
                defaultValue: new byte[0]);

            migrationBuilder.AddColumn<byte[]>(
                name: "RowVersion",
                table: "Categories",
                type: "rowversion",
                rowVersion: true,
                nullable: false,
                defaultValue: new byte[0]);

            migrationBuilder.AddUniqueConstraint(
                name: "AK_DeliveryZones_StoreId_Id",
                table: "DeliveryZones",
                columns: new[] { "StoreId", "Id" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_OrderStatusHistories_FromFulfillmentStatus",
                table: "OrderStatusHistories",
                sql: "[FromFulfillmentStatus] IS NULL OR [FromFulfillmentStatus] IN (1, 2, 3, 4, 5, 6, 7, 8)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_OrderStatusHistories_FromOrderStatus",
                table: "OrderStatusHistories",
                sql: "[FromOrderStatus] IS NULL OR [FromOrderStatus] IN (1, 2, 3, 4, 5)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_OrderStatusHistories_ToFulfillmentStatus",
                table: "OrderStatusHistories",
                sql: "[ToFulfillmentStatus] IN (1, 2, 3, 4, 5, 6, 7, 8)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_OrderStatusHistories_ToOrderStatus",
                table: "OrderStatusHistories",
                sql: "[ToOrderStatus] IN (1, 2, 3, 4, 5)");

            migrationBuilder.CreateIndex(
                name: "IX_Orders_Pending_ReservationExpiresAtUtc_Id",
                table: "Orders",
                columns: new[] { "OrderStatus", "ReservationExpiresAtUtc", "Id" },
                filter: "[OrderStatus] = 1");

            migrationBuilder.CreateIndex(
                name: "IX_Orders_StoreId_CreatedAtUtc_Id",
                table: "Orders",
                columns: new[] { "StoreId", "CreatedAtUtc", "Id" },
                descending: new[] { false, true, false });

            migrationBuilder.CreateIndex(
                name: "IX_Orders_StoreId_DeliveryZoneId",
                table: "Orders",
                columns: new[] { "StoreId", "DeliveryZoneId" });

            migrationBuilder.CreateIndex(
                name: "IX_OrderItems_StoreId_ProductId",
                table: "OrderItems",
                columns: new[] { "StoreId", "ProductId" });

            migrationBuilder.CreateIndex(
                name: "IX_CheckoutRequests_ExpiresAtUtc_Id",
                table: "CheckoutRequests",
                columns: new[] { "ExpiresAtUtc", "Id" });

            migrationBuilder.AddForeignKey(
                name: "FK_OrderItems_Products_StoreId_ProductId",
                table: "OrderItems",
                columns: new[] { "StoreId", "ProductId" },
                principalTable: "Products",
                principalColumns: new[] { "StoreId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Orders_DeliveryZones_StoreId_DeliveryZoneId",
                table: "Orders",
                columns: new[] { "StoreId", "DeliveryZoneId" },
                principalTable: "DeliveryZones",
                principalColumns: new[] { "StoreId", "Id" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_OrderItems_Products_StoreId_ProductId",
                table: "OrderItems");

            migrationBuilder.DropForeignKey(
                name: "FK_Orders_DeliveryZones_StoreId_DeliveryZoneId",
                table: "Orders");

            migrationBuilder.DropCheckConstraint(
                name: "CK_OrderStatusHistories_FromFulfillmentStatus",
                table: "OrderStatusHistories");

            migrationBuilder.DropCheckConstraint(
                name: "CK_OrderStatusHistories_FromOrderStatus",
                table: "OrderStatusHistories");

            migrationBuilder.DropCheckConstraint(
                name: "CK_OrderStatusHistories_ToFulfillmentStatus",
                table: "OrderStatusHistories");

            migrationBuilder.DropCheckConstraint(
                name: "CK_OrderStatusHistories_ToOrderStatus",
                table: "OrderStatusHistories");

            migrationBuilder.DropIndex(
                name: "IX_Orders_Pending_ReservationExpiresAtUtc_Id",
                table: "Orders");

            migrationBuilder.DropIndex(
                name: "IX_Orders_StoreId_CreatedAtUtc_Id",
                table: "Orders");

            migrationBuilder.DropIndex(
                name: "IX_Orders_StoreId_DeliveryZoneId",
                table: "Orders");

            migrationBuilder.DropIndex(
                name: "IX_OrderItems_StoreId_ProductId",
                table: "OrderItems");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_DeliveryZones_StoreId_Id",
                table: "DeliveryZones");

            migrationBuilder.DropIndex(
                name: "IX_CheckoutRequests_ExpiresAtUtc_Id",
                table: "CheckoutRequests");

            migrationBuilder.DropColumn(
                name: "RowVersion",
                table: "StoreSettings");

            migrationBuilder.DropColumn(
                name: "RowVersion",
                table: "Stores");

            migrationBuilder.DropColumn(
                name: "RowVersion",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "RowVersion",
                table: "DeliveryZones");

            migrationBuilder.DropColumn(
                name: "RowVersion",
                table: "Categories");

            migrationBuilder.AlterColumn<string>(
                name: "DeliveryZoneName",
                table: "Orders",
                type: "nvarchar(120)",
                maxLength: 120,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(200)",
                oldMaxLength: 200,
                oldNullable: true);
        }
    }
}
