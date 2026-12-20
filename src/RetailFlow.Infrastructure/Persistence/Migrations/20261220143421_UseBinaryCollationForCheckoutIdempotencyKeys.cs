using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailFlow.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class UseBinaryCollationForCheckoutIdempotencyKeys : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UX_Orders_StoreId_CustomerId_CheckoutIdempotencyKey",
                table: "Orders");

            migrationBuilder.DropIndex(
                name: "UX_CheckoutRequests_StoreId_CustomerId_IdempotencyKey",
                table: "CheckoutRequests");

            migrationBuilder.AlterColumn<string>(
                name: "CheckoutIdempotencyKey",
                table: "Orders",
                type: "nvarchar(128)",
                maxLength: 128,
                nullable: true,
                collation: "Latin1_General_100_BIN2",
                oldClrType: typeof(string),
                oldType: "nvarchar(128)",
                oldMaxLength: 128,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "IdempotencyKey",
                table: "CheckoutRequests",
                type: "nvarchar(128)",
                maxLength: 128,
                nullable: false,
                collation: "Latin1_General_100_BIN2",
                oldClrType: typeof(string),
                oldType: "nvarchar(128)",
                oldMaxLength: 128);

            migrationBuilder.CreateIndex(
                name: "UX_Orders_StoreId_CustomerId_CheckoutIdempotencyKey",
                table: "Orders",
                columns: new[] { "StoreId", "CustomerId", "CheckoutIdempotencyKey" },
                unique: true,
                filter: "[CheckoutIdempotencyKey] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UX_CheckoutRequests_StoreId_CustomerId_IdempotencyKey",
                table: "CheckoutRequests",
                columns: new[] { "StoreId", "CustomerId", "IdempotencyKey" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UX_Orders_StoreId_CustomerId_CheckoutIdempotencyKey",
                table: "Orders");

            migrationBuilder.DropIndex(
                name: "UX_CheckoutRequests_StoreId_CustomerId_IdempotencyKey",
                table: "CheckoutRequests");

            migrationBuilder.AlterColumn<string>(
                name: "CheckoutIdempotencyKey",
                table: "Orders",
                type: "nvarchar(128)",
                maxLength: 128,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(128)",
                oldMaxLength: 128,
                oldNullable: true,
                oldCollation: "Latin1_General_100_BIN2");

            migrationBuilder.AlterColumn<string>(
                name: "IdempotencyKey",
                table: "CheckoutRequests",
                type: "nvarchar(128)",
                maxLength: 128,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(128)",
                oldMaxLength: 128,
                oldCollation: "Latin1_General_100_BIN2");

            migrationBuilder.CreateIndex(
                name: "UX_Orders_StoreId_CustomerId_CheckoutIdempotencyKey",
                table: "Orders",
                columns: new[] { "StoreId", "CustomerId", "CheckoutIdempotencyKey" },
                unique: true,
                filter: "[CheckoutIdempotencyKey] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UX_CheckoutRequests_StoreId_CustomerId_IdempotencyKey",
                table: "CheckoutRequests",
                columns: new[] { "StoreId", "CustomerId", "IdempotencyKey" },
                unique: true);
        }
    }
}
