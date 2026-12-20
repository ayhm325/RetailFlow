using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailFlow.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddOrderDurableCheckoutIdempotency : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CheckoutIdempotencyKey",
                table: "Orders",
                type: "nvarchar(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CheckoutRequestHash",
                table: "Orders",
                type: "char(64)",
                maxLength: 64,
                nullable: true);

            // Safe backfill: copy only provable Completed CheckoutRequests (Status = 2)
            // matching an existing Order for the same StoreId and CustomerId.
            // Duplicate (StoreId, CustomerId, IdempotencyKey) rows, if any, are excluded
            // so legacy anomalies never corrupt the filtered unique index.
            migrationBuilder.Sql("""
                EXEC(N'
                    WITH Eligible AS (
                        SELECT
                            cr.StoreId,
                            cr.CustomerId,
                            cr.OrderId,
                            cr.IdempotencyKey,
                            cr.RequestHash,
                            ROW_NUMBER() OVER (
                                PARTITION BY cr.StoreId, cr.CustomerId, cr.IdempotencyKey
                                ORDER BY cr.CompletedAtUtc DESC, cr.CreatedAtUtc DESC, cr.Id DESC
                            ) AS KeyRank,
                            ROW_NUMBER() OVER (
                                PARTITION BY cr.OrderId
                                ORDER BY cr.CompletedAtUtc DESC, cr.CreatedAtUtc DESC, cr.Id DESC
                            ) AS OrderRank
                        FROM dbo.CheckoutRequests cr
                        WHERE cr.Status = 2
                          AND cr.OrderId IS NOT NULL
                          AND cr.IdempotencyKey IS NOT NULL
                          AND LEN(LTRIM(RTRIM(cr.IdempotencyKey))) BETWEEN 1 AND 128
                          AND cr.RequestHash IS NOT NULL
                          AND LEN(cr.RequestHash) = 64
                    )
                    UPDATE o
                    SET
                        o.CheckoutIdempotencyKey = e.IdempotencyKey,
                        o.CheckoutRequestHash = e.RequestHash
                    FROM dbo.Orders o
                    INNER JOIN Eligible e
                        ON o.StoreId = e.StoreId
                       AND o.CustomerId = e.CustomerId
                       AND o.Id = e.OrderId
                    WHERE e.KeyRank = 1
                      AND e.OrderRank = 1
                      AND o.CheckoutIdempotencyKey IS NULL;
                ');
                """);

            migrationBuilder.CreateIndex(
                name: "UX_Orders_StoreId_CustomerId_CheckoutIdempotencyKey",
                table: "Orders",
                columns: new[] { "StoreId", "CustomerId", "CheckoutIdempotencyKey" },
                unique: true,
                filter: "[CheckoutIdempotencyKey] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UX_Orders_StoreId_CustomerId_CheckoutIdempotencyKey",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "CheckoutIdempotencyKey",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "CheckoutRequestHash",
                table: "Orders");
        }
    }
}
