using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailFlow.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPerItemStockCountLockAndObservation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CountObservedAtUtc",
                table: "StockCountLines",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "HasActiveLease",
                table: "StockCountLines",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "LeaseAcquiredAtUtc",
                table: "StockCountLines",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "LeaseExpiresAtUtc",
                table: "StockCountLines",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "LeaseOwnerUserId",
                table: "StockCountLines",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ObservedOnHand",
                table: "StockCountLines",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ObservedReserved",
                table: "StockCountLines",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<byte[]>(
                name: "ObservedRowVersion",
                table: "StockCountLines",
                type: "varbinary(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ReconciledAtUtc",
                table: "StockCountLines",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ReconciledByUserId",
                table: "StockCountLines",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<byte>(
                name: "VarianceReasonCode",
                table: "StockCountLines",
                type: "tinyint",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_StockCountLines_StoreId_ActiveLease",
                table: "StockCountLines",
                columns: new[] { "StoreId", "HasActiveLease", "LeaseExpiresAtUtc" });

            migrationBuilder.CreateIndex(
                name: "UX_StockCountLines_ActiveLease_Simple",
                table: "StockCountLines",
                columns: new[] { "StoreId", "ProductId" },
                unique: true,
                filter: "[VariantId] IS NULL AND [HasActiveLease] = 1");

            migrationBuilder.CreateIndex(
                name: "UX_StockCountLines_ActiveLease_Variant",
                table: "StockCountLines",
                columns: new[] { "StoreId", "ProductId", "VariantId" },
                unique: true,
                filter: "[VariantId] IS NOT NULL AND [HasActiveLease] = 1");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_StockCountLines_StoreId_ActiveLease",
                table: "StockCountLines");

            migrationBuilder.DropIndex(
                name: "UX_StockCountLines_ActiveLease_Simple",
                table: "StockCountLines");

            migrationBuilder.DropIndex(
                name: "UX_StockCountLines_ActiveLease_Variant",
                table: "StockCountLines");

            migrationBuilder.DropColumn(
                name: "CountObservedAtUtc",
                table: "StockCountLines");

            migrationBuilder.DropColumn(
                name: "HasActiveLease",
                table: "StockCountLines");

            migrationBuilder.DropColumn(
                name: "LeaseAcquiredAtUtc",
                table: "StockCountLines");

            migrationBuilder.DropColumn(
                name: "LeaseExpiresAtUtc",
                table: "StockCountLines");

            migrationBuilder.DropColumn(
                name: "LeaseOwnerUserId",
                table: "StockCountLines");

            migrationBuilder.DropColumn(
                name: "ObservedOnHand",
                table: "StockCountLines");

            migrationBuilder.DropColumn(
                name: "ObservedReserved",
                table: "StockCountLines");

            migrationBuilder.DropColumn(
                name: "ObservedRowVersion",
                table: "StockCountLines");

            migrationBuilder.DropColumn(
                name: "ReconciledAtUtc",
                table: "StockCountLines");

            migrationBuilder.DropColumn(
                name: "ReconciledByUserId",
                table: "StockCountLines");

            migrationBuilder.DropColumn(
                name: "VarianceReasonCode",
                table: "StockCountLines");
        }
    }
}
