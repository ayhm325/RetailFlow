using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailFlow.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddInventoryLedgerAndLowStockThreshold : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_InventoryAdjustments_OrderItems_StoreId_OrderId_OrderItemId",
                table: "InventoryAdjustments");

            migrationBuilder.DropForeignKey(
                name: "FK_InventoryAdjustments_Orders_StoreId_OrderId",
                table: "InventoryAdjustments");

            migrationBuilder.DropIndex(
                name: "IX_InventoryAdjustments_StoreId_OrderId_OrderItemId",
                table: "InventoryAdjustments");

            migrationBuilder.DropIndex(
                name: "UX_InventoryAdjustments_OrderItem_WriteOff",
                table: "InventoryAdjustments");

            migrationBuilder.DropCheckConstraint(
                name: "CK_InventoryAdjustments_Deltas_Negative",
                table: "InventoryAdjustments");

            migrationBuilder.DropCheckConstraint(
                name: "CK_InventoryAdjustments_OperationType",
                table: "InventoryAdjustments");

            migrationBuilder.AddColumn<int>(
                name: "LowStockThreshold",
                table: "StoreSettings",
                type: "int",
                nullable: false,
                defaultValue: 5);

            migrationBuilder.AlterColumn<Guid>(
                name: "OrderItemId",
                table: "InventoryAdjustments",
                type: "uniqueidentifier",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier");

            migrationBuilder.AlterColumn<Guid>(
                name: "OrderId",
                table: "InventoryAdjustments",
                type: "uniqueidentifier",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier");

            migrationBuilder.AlterColumn<Guid>(
                name: "ActorUserId",
                table: "InventoryAdjustments",
                type: "uniqueidentifier",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier");

            migrationBuilder.CreateIndex(
                name: "IX_InventoryAdjustments_StoreId_OrderId_OrderItemId",
                table: "InventoryAdjustments",
                columns: new[] { "StoreId", "OrderId", "OrderItemId" });

            migrationBuilder.CreateIndex(
                name: "IX_InventoryAdjustments_StoreId_OccurredAtUtc",
                table: "InventoryAdjustments",
                columns: new[] { "StoreId", "OccurredAtUtc" });

            migrationBuilder.CreateIndex(
                name: "UX_InventoryAdjustments_OrderItem_WriteOff",
                table: "InventoryAdjustments",
                columns: new[] { "StoreId", "OrderItemId" },
                unique: true,
                filter: "[OperationType] IN (1, 2)");

            migrationBuilder.CreateIndex(
                name: "UX_InventoryAdjustments_OrderItem_Commit",
                table: "InventoryAdjustments",
                columns: new[] { "StoreId", "OrderItemId" },
                unique: true,
                filter: "[OperationType] = 6");

            migrationBuilder.AddForeignKey(
                name: "FK_InventoryAdjustments_Orders_StoreId_OrderId",
                table: "InventoryAdjustments",
                columns: new[] { "StoreId", "OrderId" },
                principalTable: "Orders",
                principalColumns: new[] { "StoreId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_InventoryAdjustments_OrderItems_StoreId_OrderId_OrderItemId",
                table: "InventoryAdjustments",
                columns: new[] { "StoreId", "OrderId", "OrderItemId" },
                principalTable: "OrderItems",
                principalColumns: new[] { "StoreId", "OrderId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddCheckConstraint(
                name: "CK_InventoryAdjustments_Deltas_ByOperationType",
                table: "InventoryAdjustments",
                sql: "([OperationType] IN (1, 2, 6) AND [OnHandDelta] < 0 AND [ReservedDelta] = [OnHandDelta]) OR ([OperationType] IN (3, 4) AND [OnHandDelta] > 0 AND [ReservedDelta] = 0) OR ([OperationType] = 5 AND [OnHandDelta] < 0 AND [ReservedDelta] = 0)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_InventoryAdjustments_OrderReference_ByOperationType",
                table: "InventoryAdjustments",
                sql: "([OperationType] IN (1, 2, 6) AND [OrderId] IS NOT NULL AND [OrderItemId] IS NOT NULL) OR ([OperationType] IN (3, 4, 5) AND [OrderId] IS NULL AND [OrderItemId] IS NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_InventoryAdjustments_OperationType",
                table: "InventoryAdjustments",
                sql: "[OperationType] IN (1, 2, 3, 4, 5, 6)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
IF EXISTS (
    SELECT 1
    FROM [dbo].[InventoryAdjustments]
    WHERE [OrderId] IS NULL
       OR [OrderItemId] IS NULL
       OR [ActorUserId] IS NULL
       OR [OperationType] NOT IN (1, 2)
)
BEGIN
    THROW 51000, 'Cannot rollback AddInventoryLedgerAndLowStockThreshold: InventoryAdjustments contains non-order or NULL-reference records incompatible with the prior schema.', 1;
END");

            migrationBuilder.DropForeignKey(
                name: "FK_InventoryAdjustments_OrderItems_StoreId_OrderId_OrderItemId",
                table: "InventoryAdjustments");

            migrationBuilder.DropForeignKey(
                name: "FK_InventoryAdjustments_Orders_StoreId_OrderId",
                table: "InventoryAdjustments");

            migrationBuilder.DropIndex(
                name: "IX_InventoryAdjustments_StoreId_OrderId_OrderItemId",
                table: "InventoryAdjustments");

            migrationBuilder.DropIndex(
                name: "IX_InventoryAdjustments_StoreId_OccurredAtUtc",
                table: "InventoryAdjustments");

            migrationBuilder.DropIndex(
                name: "UX_InventoryAdjustments_OrderItem_WriteOff",
                table: "InventoryAdjustments");

            migrationBuilder.DropIndex(
                name: "UX_InventoryAdjustments_OrderItem_Commit",
                table: "InventoryAdjustments");

            migrationBuilder.DropCheckConstraint(
                name: "CK_InventoryAdjustments_Deltas_ByOperationType",
                table: "InventoryAdjustments");

            migrationBuilder.DropCheckConstraint(
                name: "CK_InventoryAdjustments_OrderReference_ByOperationType",
                table: "InventoryAdjustments");

            migrationBuilder.DropCheckConstraint(
                name: "CK_InventoryAdjustments_OperationType",
                table: "InventoryAdjustments");

            migrationBuilder.DropColumn(
                name: "LowStockThreshold",
                table: "StoreSettings");

            migrationBuilder.AlterColumn<Guid>(
                name: "OrderItemId",
                table: "InventoryAdjustments",
                type: "uniqueidentifier",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier",
                oldNullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "OrderId",
                table: "InventoryAdjustments",
                type: "uniqueidentifier",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier",
                oldNullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "ActorUserId",
                table: "InventoryAdjustments",
                type: "uniqueidentifier",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_InventoryAdjustments_StoreId_OrderId_OrderItemId",
                table: "InventoryAdjustments",
                columns: new[] { "StoreId", "OrderId", "OrderItemId" });

            migrationBuilder.CreateIndex(
                name: "UX_InventoryAdjustments_OrderItem_WriteOff",
                table: "InventoryAdjustments",
                columns: new[] { "StoreId", "OrderItemId" },
                unique: true,
                filter: "[OperationType] IN (1, 2)");

            migrationBuilder.AddForeignKey(
                name: "FK_InventoryAdjustments_Orders_StoreId_OrderId",
                table: "InventoryAdjustments",
                columns: new[] { "StoreId", "OrderId" },
                principalTable: "Orders",
                principalColumns: new[] { "StoreId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_InventoryAdjustments_OrderItems_StoreId_OrderId_OrderItemId",
                table: "InventoryAdjustments",
                columns: new[] { "StoreId", "OrderId", "OrderItemId" },
                principalTable: "OrderItems",
                principalColumns: new[] { "StoreId", "OrderId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddCheckConstraint(
                name: "CK_InventoryAdjustments_Deltas_Negative",
                table: "InventoryAdjustments",
                sql: "[OnHandDelta] < 0 AND [ReservedDelta] < 0 AND [OnHandDelta] = [ReservedDelta]");

            migrationBuilder.AddCheckConstraint(
                name: "CK_InventoryAdjustments_OperationType",
                table: "InventoryAdjustments",
                sql: "[OperationType] IN (1, 2)");
        }
    }
}
