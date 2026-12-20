using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailFlow.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCustomerReturnIdempotencyAndConstraints : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CreateIdempotencyKey",
                table: "CustomerReturns",
                type: "nvarchar(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CreateRequestHash",
                table: "CustomerReturns",
                type: "char(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "UX_CustomerReturns_StoreId_OrderId_CreateIdempotencyKey",
                table: "CustomerReturns",
                columns: new[] { "StoreId", "OrderId", "CreateIdempotencyKey" },
                unique: true,
                filter: "[CreateIdempotencyKey] IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_CustomerReturns_EligibleRefundAmount_NonNegative",
                table: "CustomerReturns",
                sql: "[EligibleRefundAmount] >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_CustomerReturns_RefundStatus",
                table: "CustomerReturns",
                sql: "[RefundStatus] IN (1, 2, 3, 4, 5, 6)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_CustomerReturns_Status",
                table: "CustomerReturns",
                sql: "[Status] IN (1, 2, 3, 4, 5, 6)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_CustomerReturnItems_Disposition",
                table: "CustomerReturnItems",
                sql: "[Disposition] IN (0, 1, 2, 3, 4)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_CustomerReturnItems_UnitPrice_NonNegative",
                table: "CustomerReturnItems",
                sql: "[UnitPrice] >= 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UX_CustomerReturns_StoreId_OrderId_CreateIdempotencyKey",
                table: "CustomerReturns");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CustomerReturns_EligibleRefundAmount_NonNegative",
                table: "CustomerReturns");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CustomerReturns_RefundStatus",
                table: "CustomerReturns");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CustomerReturns_Status",
                table: "CustomerReturns");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CustomerReturnItems_Disposition",
                table: "CustomerReturnItems");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CustomerReturnItems_UnitPrice_NonNegative",
                table: "CustomerReturnItems");

            migrationBuilder.DropColumn(
                name: "CreateIdempotencyKey",
                table: "CustomerReturns");

            migrationBuilder.DropColumn(
                name: "CreateRequestHash",
                table: "CustomerReturns");
        }
    }
}
