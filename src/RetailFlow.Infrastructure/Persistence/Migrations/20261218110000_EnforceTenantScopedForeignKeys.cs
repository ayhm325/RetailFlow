using Microsoft.EntityFrameworkCore.Migrations;
using RetailFlow.Infrastructure.Persistence;

#nullable disable

namespace RetailFlow.Infrastructure.Persistence.Migrations;

public partial class EnforceTenantScopedForeignKeys : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Fail safely instead of silently blessing pre-existing cross-tenant relationships.
        migrationBuilder.Sql("""
            IF EXISTS (
                SELECT 1 FROM dbo.CodCollectionLedgerEntries e
                INNER JOIN dbo.Orders o ON o.Id = e.OrderId
                WHERE e.StoreId <> o.StoreId
            ) THROW 51010, 'Tenant integrity preflight failed: COD ledger entry references an order from another store.', 1;

            IF EXISTS (
                SELECT 1 FROM dbo.CodCollectionLedgerEntries e
                INNER JOIN dbo.CashReconciliationSessions s ON s.Id = e.CashSessionId
                WHERE e.CashSessionId IS NOT NULL AND e.StoreId <> s.StoreId
            ) THROW 51011, 'Tenant integrity preflight failed: COD ledger entry references a cash session from another store.', 1;

            IF EXISTS (
                SELECT 1 FROM dbo.CodCollectionLedgerEntries e
                LEFT JOIN dbo.CodCollectionLedgerEntries p ON p.Id = e.ParentEntryId
                WHERE e.ParentEntryId IS NOT NULL AND (p.Id IS NULL OR e.StoreId <> p.StoreId)
            ) THROW 51012, 'Tenant integrity preflight failed: COD ledger correction references a parent entry from another store.', 1;

            IF EXISTS (
                SELECT 1 FROM dbo.CustomerReturns r
                INNER JOIN dbo.Orders o ON o.Id = r.OrderId
                WHERE r.StoreId <> o.StoreId
            ) THROW 51013, 'Tenant integrity preflight failed: customer return references an order from another store.', 1;

            IF EXISTS (
                SELECT 1 FROM dbo.CustomerReturnItems i
                INNER JOIN dbo.CustomerReturns r ON r.Id = i.CustomerReturnId
                WHERE i.StoreId <> r.StoreId
            ) THROW 51014, 'Tenant integrity preflight failed: return item references a return from another store.', 1;

            IF EXISTS (
                SELECT 1 FROM dbo.CustomerReturnItems i
                LEFT JOIN dbo.OrderItems oi ON oi.Id = i.OrderItemId
                WHERE oi.Id IS NULL OR i.StoreId <> oi.StoreId
            ) THROW 51015, 'Tenant integrity preflight failed: return item references an order item from another store.', 1;

            IF EXISTS (
                SELECT 1 FROM dbo.CustomerReturnItems i
                LEFT JOIN dbo.Products p ON p.Id = i.ProductId
                WHERE p.Id IS NULL OR i.StoreId <> p.StoreId
            ) THROW 51016, 'Tenant integrity preflight failed: return item references a product from another store.', 1;

            IF EXISTS (
                SELECT 1 FROM dbo.CustomerReturnItems i
                LEFT JOIN dbo.ProductVariants v ON v.Id = i.VariantId
                WHERE i.VariantId IS NOT NULL AND (v.Id IS NULL OR i.StoreId <> v.StoreId OR i.ProductId <> v.ProductId)
            ) THROW 51017, 'Tenant integrity preflight failed: return item references a variant outside its store/product.', 1;

            IF EXISTS (
                SELECT 1 FROM dbo.StockCountLines l
                INNER JOIN dbo.StockCountSessions s ON s.Id = l.StockCountSessionId
                WHERE l.StoreId <> s.StoreId
            ) THROW 51018, 'Tenant integrity preflight failed: stock count line references a session from another store.', 1;

            IF EXISTS (
                SELECT 1 FROM dbo.StockCountLines l
                LEFT JOIN dbo.Products p ON p.Id = l.ProductId
                WHERE p.Id IS NULL OR l.StoreId <> p.StoreId
            ) THROW 51019, 'Tenant integrity preflight failed: stock count line references a product from another store.', 1;

            IF EXISTS (
                SELECT 1 FROM dbo.StockCountLines l
                LEFT JOIN dbo.ProductVariants v ON v.Id = l.VariantId
                WHERE l.VariantId IS NOT NULL AND (v.Id IS NULL OR l.StoreId <> v.StoreId OR l.ProductId <> v.ProductId)
            ) THROW 51020, 'Tenant integrity preflight failed: stock count line references a variant outside its store/product.', 1;

            IF EXISTS (
                SELECT 1 FROM dbo.StockCountLines l
                LEFT JOIN dbo.InventoryAdjustments a ON a.Id = l.InventoryAdjustmentId
                WHERE l.InventoryAdjustmentId IS NOT NULL AND (a.Id IS NULL OR l.StoreId <> a.StoreId)
            ) THROW 51023, 'Tenant integrity preflight failed: stock count line references an inventory adjustment from another store or a missing adjustment.', 1;

            """);

        migrationBuilder.DropForeignKey(
            name: "FK_CodCollectionLedgerEntries_Orders_OrderId",
            table: "CodCollectionLedgerEntries");
        migrationBuilder.DropForeignKey(
            name: "FK_CodCollectionLedgerEntries_CashReconciliationSessions_CashSessionId",
            table: "CodCollectionLedgerEntries");
        migrationBuilder.DropForeignKey(
            name: "FK_CustomerReturns_Orders_OrderId",
            table: "CustomerReturns");
        migrationBuilder.DropForeignKey(
            name: "FK_CustomerReturnItems_CustomerReturns_CustomerReturnId",
            table: "CustomerReturnItems");
        migrationBuilder.DropForeignKey(
            name: "FK_StockCountLines_StockCountSessions_StockCountSessionId",
            table: "StockCountLines");

        migrationBuilder.DropIndex("IX_CodCollectionLedgerEntries_CashSessionId", "CodCollectionLedgerEntries");
        migrationBuilder.DropIndex("IX_CodCollectionLedgerEntries_OrderId", "CodCollectionLedgerEntries");
        migrationBuilder.DropIndex("IX_CustomerReturns_OrderId", "CustomerReturns");
        migrationBuilder.DropIndex("IX_CustomerReturnItems_CustomerReturnId", "CustomerReturnItems");
        migrationBuilder.DropIndex("IX_StockCountLines_StockCountSessionId", "StockCountLines");


        migrationBuilder.AddUniqueConstraint(
            name: "AK_CashReconciliationSessions_StoreId_Id",
            table: "CashReconciliationSessions",
            columns: new[] { "StoreId", "Id" });

        migrationBuilder.AddUniqueConstraint(
            name: "AK_CodCollectionLedger_StoreId_Id",
            table: "CodCollectionLedgerEntries",
            columns: new[] { "StoreId", "Id" });

        migrationBuilder.AddUniqueConstraint(
            name: "AK_CustomerReturns_StoreId_Id",
            table: "CustomerReturns",
            columns: new[] { "StoreId", "Id" });

        migrationBuilder.AddUniqueConstraint(
            name: "AK_InventoryAdjustments_StoreId_Id",
            table: "InventoryAdjustments",
            columns: new[] { "StoreId", "Id" });

        migrationBuilder.AddUniqueConstraint(
            name: "AK_StockCountSessions_StoreId_Id",
            table: "StockCountSessions",
            columns: new[] { "StoreId", "Id" });

        migrationBuilder.CreateIndex(
            name: "IX_CodCollectionLedger_StoreId_CashSessionId",
            table: "CodCollectionLedgerEntries",
            columns: new[] { "StoreId", "CashSessionId" });

        migrationBuilder.CreateIndex(
            name: "IX_CodCollectionLedger_StoreId_ParentEntryId",
            table: "CodCollectionLedgerEntries",
            columns: new[] { "StoreId", "ParentEntryId" });

        migrationBuilder.CreateIndex(
            name: "IX_CustomerReturnItems_StoreId_CustomerReturnId",
            table: "CustomerReturnItems",
            columns: new[] { "StoreId", "CustomerReturnId" });

        migrationBuilder.CreateIndex(
            name: "IX_CustomerReturnItems_StoreId_ProductId",
            table: "CustomerReturnItems",
            columns: new[] { "StoreId", "ProductId" });

        migrationBuilder.CreateIndex(
            name: "IX_CustomerReturnItems_StoreId_ProductId_VariantId",
            table: "CustomerReturnItems",
            columns: new[] { "StoreId", "ProductId", "VariantId" });

        migrationBuilder.CreateIndex(
            name: "IX_StockCountLines_StoreId_ProductId",
            table: "StockCountLines",
            columns: new[] { "StoreId", "ProductId" });

        migrationBuilder.CreateIndex(
            name: "IX_StockCountLines_StoreId_ProductId_VariantId",
            table: "StockCountLines",
            columns: new[] { "StoreId", "ProductId", "VariantId" });

        migrationBuilder.CreateIndex(
            name: "IX_StockCountLines_StoreId_InventoryAdjustmentId",
            table: "StockCountLines",
            columns: new[] { "StoreId", "InventoryAdjustmentId" });

        migrationBuilder.AddForeignKey(
            name: "FK_CodCollectionLedgerEntries_Orders_StoreId_OrderId",
            table: "CodCollectionLedgerEntries",
            columns: new[] { "StoreId", "OrderId" },
            principalTable: "Orders",
            principalColumns: new[] { "StoreId", "Id" },
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "FK_CodCollectionLedgerEntries_CashSessions_StoreId_CashSessionId",
            table: "CodCollectionLedgerEntries",
            columns: new[] { "StoreId", "CashSessionId" },
            principalTable: "CashReconciliationSessions",
            principalColumns: new[] { "StoreId", "Id" },
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "FK_CodCollectionLedgerEntries_Parent_StoreId_ParentEntryId",
            table: "CodCollectionLedgerEntries",
            columns: new[] { "StoreId", "ParentEntryId" },
            principalTable: "CodCollectionLedgerEntries",
            principalColumns: new[] { "StoreId", "Id" },
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "FK_CustomerReturns_Orders_StoreId_OrderId",
            table: "CustomerReturns",
            columns: new[] { "StoreId", "OrderId" },
            principalTable: "Orders",
            principalColumns: new[] { "StoreId", "Id" },
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "FK_CustomerReturnItems_Returns_StoreId_CustomerReturnId",
            table: "CustomerReturnItems",
            columns: new[] { "StoreId", "CustomerReturnId" },
            principalTable: "CustomerReturns",
            principalColumns: new[] { "StoreId", "Id" },
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "FK_CustomerReturnItems_OrderItems_StoreId_OrderItemId",
            table: "CustomerReturnItems",
            columns: new[] { "StoreId", "OrderItemId" },
            principalTable: "OrderItems",
            principalColumns: new[] { "StoreId", "Id" },
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "FK_CustomerReturnItems_Products_StoreId_ProductId",
            table: "CustomerReturnItems",
            columns: new[] { "StoreId", "ProductId" },
            principalTable: "Products",
            principalColumns: new[] { "StoreId", "Id" },
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "FK_CustomerReturnItems_Variants_StoreId_ProductId_VariantId",
            table: "CustomerReturnItems",
            columns: new[] { "StoreId", "ProductId", "VariantId" },
            principalTable: "ProductVariants",
            principalColumns: new[] { "StoreId", "ProductId", "Id" },
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "FK_StockCountLines_InventoryAdjustments_StoreId_InventoryAdjustmentId",
            table: "StockCountLines",
            columns: new[] { "StoreId", "InventoryAdjustmentId" },
            principalTable: "InventoryAdjustments",
            principalColumns: new[] { "StoreId", "Id" },
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "FK_StockCountLines_Sessions_StoreId_StockCountSessionId",
            table: "StockCountLines",
            columns: new[] { "StoreId", "StockCountSessionId" },
            principalTable: "StockCountSessions",
            principalColumns: new[] { "StoreId", "Id" },
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "FK_StockCountLines_Products_StoreId_ProductId",
            table: "StockCountLines",
            columns: new[] { "StoreId", "ProductId" },
            principalTable: "Products",
            principalColumns: new[] { "StoreId", "Id" },
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "FK_StockCountLines_Variants_StoreId_ProductId_VariantId",
            table: "StockCountLines",
            columns: new[] { "StoreId", "ProductId", "VariantId" },
            principalTable: "ProductVariants",
            principalColumns: new[] { "StoreId", "ProductId", "Id" },
            onDelete: ReferentialAction.Restrict);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey("FK_CodCollectionLedgerEntries_Orders_StoreId_OrderId", "CodCollectionLedgerEntries");
        migrationBuilder.DropForeignKey("FK_CodCollectionLedgerEntries_CashSessions_StoreId_CashSessionId", "CodCollectionLedgerEntries");
        migrationBuilder.DropForeignKey("FK_CodCollectionLedgerEntries_Parent_StoreId_ParentEntryId", "CodCollectionLedgerEntries");
        migrationBuilder.DropForeignKey("FK_CustomerReturns_Orders_StoreId_OrderId", "CustomerReturns");
        migrationBuilder.DropForeignKey("FK_CustomerReturnItems_Returns_StoreId_CustomerReturnId", "CustomerReturnItems");
        migrationBuilder.DropForeignKey("FK_CustomerReturnItems_OrderItems_StoreId_OrderItemId", "CustomerReturnItems");
        migrationBuilder.DropForeignKey("FK_CustomerReturnItems_Products_StoreId_ProductId", "CustomerReturnItems");
        migrationBuilder.DropForeignKey("FK_CustomerReturnItems_Variants_StoreId_ProductId_VariantId", "CustomerReturnItems");
        migrationBuilder.DropForeignKey("FK_StockCountLines_InventoryAdjustments_StoreId_InventoryAdjustmentId", "StockCountLines");
        migrationBuilder.DropForeignKey("FK_StockCountLines_Sessions_StoreId_StockCountSessionId", "StockCountLines");
        migrationBuilder.DropForeignKey("FK_StockCountLines_Products_StoreId_ProductId", "StockCountLines");
        migrationBuilder.DropForeignKey("FK_StockCountLines_Variants_StoreId_ProductId_VariantId", "StockCountLines");

        migrationBuilder.DropIndex("IX_CodCollectionLedger_StoreId_CashSessionId", "CodCollectionLedgerEntries");
        migrationBuilder.DropIndex("IX_CodCollectionLedger_StoreId_ParentEntryId", "CodCollectionLedgerEntries");
        migrationBuilder.DropIndex("IX_CustomerReturnItems_StoreId_CustomerReturnId", "CustomerReturnItems");
        migrationBuilder.DropIndex("IX_CustomerReturnItems_StoreId_ProductId", "CustomerReturnItems");
        migrationBuilder.DropIndex("IX_CustomerReturnItems_StoreId_ProductId_VariantId", "CustomerReturnItems");
        migrationBuilder.DropIndex("IX_StockCountLines_StoreId_ProductId", "StockCountLines");
        migrationBuilder.DropIndex("IX_StockCountLines_StoreId_ProductId_VariantId", "StockCountLines");
        migrationBuilder.DropIndex("IX_StockCountLines_StoreId_InventoryAdjustmentId", "StockCountLines");

        migrationBuilder.AddForeignKey(
            name: "FK_CodCollectionLedgerEntries_Orders_OrderId",
            table: "CodCollectionLedgerEntries",
            column: "OrderId",
            principalTable: "Orders",
            principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);
        migrationBuilder.AddForeignKey(
            name: "FK_CodCollectionLedgerEntries_CashReconciliationSessions_CashSessionId",
            table: "CodCollectionLedgerEntries",
            column: "CashSessionId",
            principalTable: "CashReconciliationSessions",
            principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);
        migrationBuilder.AddForeignKey(
            name: "FK_CustomerReturns_Orders_OrderId",
            table: "CustomerReturns",
            column: "OrderId",
            principalTable: "Orders",
            principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);
        migrationBuilder.AddForeignKey(
            name: "FK_CustomerReturnItems_CustomerReturns_CustomerReturnId",
            table: "CustomerReturnItems",
            column: "CustomerReturnId",
            principalTable: "CustomerReturns",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);
        migrationBuilder.AddForeignKey(
            name: "FK_StockCountLines_StockCountSessions_StockCountSessionId",
            table: "StockCountLines",
            column: "StockCountSessionId",
            principalTable: "StockCountSessions",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.CreateIndex("IX_CodCollectionLedgerEntries_CashSessionId", "CodCollectionLedgerEntries", "CashSessionId");
        migrationBuilder.CreateIndex("IX_CodCollectionLedgerEntries_OrderId", "CodCollectionLedgerEntries", "OrderId");
        migrationBuilder.CreateIndex("IX_CustomerReturns_OrderId", "CustomerReturns", "OrderId");
        migrationBuilder.CreateIndex("IX_CustomerReturnItems_CustomerReturnId", "CustomerReturnItems", "CustomerReturnId");
        migrationBuilder.CreateIndex("IX_StockCountLines_StockCountSessionId", "StockCountLines", "StockCountSessionId");

        migrationBuilder.DropUniqueConstraint("AK_CashReconciliationSessions_StoreId_Id", "CashReconciliationSessions");
        migrationBuilder.DropUniqueConstraint("AK_CodCollectionLedger_StoreId_Id", "CodCollectionLedgerEntries");
        migrationBuilder.DropUniqueConstraint("AK_CustomerReturns_StoreId_Id", "CustomerReturns");
        migrationBuilder.DropUniqueConstraint("AK_InventoryAdjustments_StoreId_Id", "InventoryAdjustments");
        migrationBuilder.DropUniqueConstraint("AK_StockCountSessions_StoreId_Id", "StockCountSessions");
    }
}
