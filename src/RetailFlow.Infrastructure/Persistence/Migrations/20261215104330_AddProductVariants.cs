using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailFlow.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddProductVariants : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UX_InventoryItems_StoreId_ProductId",
                table: "InventoryItems");

            migrationBuilder.DropIndex(
                name: "IX_InventoryAdjustments_StoreId_ProductId",
                table: "InventoryAdjustments");

            migrationBuilder.DropIndex(
                name: "IX_CartItems_StoreId_ProductId",
                table: "CartItems");

            migrationBuilder.DropIndex(
                name: "UX_CartItems_StoreId_CartId_ProductId",
                table: "CartItems");

            migrationBuilder.AddColumn<bool>(
                name: "HasVariants",
                table: "Products",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "VariantId",
                table: "OrderItems",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "VariantSummary",
                table: "OrderItems",
                type: "nvarchar(400)",
                maxLength: 400,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "VariantId",
                table: "InventoryItems",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "VariantId",
                table: "InventoryAdjustments",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "VariantId",
                table: "CartItems",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ProductOptions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StoreId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProductId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    NormalizedName = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProductOptions", x => x.Id);
                    table.UniqueConstraint("AK_ProductOptions_StoreId_ProductId_Id", x => new { x.StoreId, x.ProductId, x.Id });
                    table.CheckConstraint("CK_ProductOptions_SortOrder_NonNegative", "[SortOrder] >= 0");
                    table.ForeignKey(
                        name: "FK_ProductOptions_Products_StoreId_ProductId",
                        columns: x => new { x.StoreId, x.ProductId },
                        principalTable: "Products",
                        principalColumns: new[] { "StoreId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ProductVariants",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StoreId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProductId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Sku = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    CombinationKey = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: false),
                    OptionSummary = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: false),
                    Price = table.Column<decimal>(type: "decimal(19,4)", precision: 19, scale: 4, nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProductVariants", x => x.Id);
                    table.UniqueConstraint("AK_ProductVariants_StoreId_Id", x => new { x.StoreId, x.Id });
                    table.UniqueConstraint("AK_ProductVariants_StoreId_ProductId_Id", x => new { x.StoreId, x.ProductId, x.Id });
                    table.CheckConstraint("CK_ProductVariants_Price_NonNegative", "[Price] IS NULL OR [Price] >= 0");
                    table.CheckConstraint("CK_ProductVariants_SortOrder_NonNegative", "[SortOrder] >= 0");
                    table.ForeignKey(
                        name: "FK_ProductVariants_Products_StoreId_ProductId",
                        columns: x => new { x.StoreId, x.ProductId },
                        principalTable: "Products",
                        principalColumns: new[] { "StoreId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ProductVariantOptionValues",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StoreId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProductId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    VariantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OptionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Value = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    NormalizedValue = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProductVariantOptionValues", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ProductVariantOptionValues_ProductOptions",
                        columns: x => new { x.StoreId, x.ProductId, x.OptionId },
                        principalTable: "ProductOptions",
                        principalColumns: new[] { "StoreId", "ProductId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ProductVariantOptionValues_ProductVariants",
                        columns: x => new { x.StoreId, x.ProductId, x.VariantId },
                        principalTable: "ProductVariants",
                        principalColumns: new[] { "StoreId", "ProductId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_OrderItems_StoreId_ProductId_VariantId",
                table: "OrderItems",
                columns: new[] { "StoreId", "ProductId", "VariantId" });

            migrationBuilder.CreateIndex(
                name: "IX_InventoryItems_StoreId_ProductId_VariantId",
                table: "InventoryItems",
                columns: new[] { "StoreId", "ProductId", "VariantId" },
                unique: true,
                filter: "[VariantId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UX_InventoryItems_StoreId_ProductId_Simple",
                table: "InventoryItems",
                columns: new[] { "StoreId", "ProductId" },
                unique: true,
                filter: "[VariantId] IS NULL");

            migrationBuilder.CreateIndex(
                name: "UX_InventoryItems_StoreId_VariantId",
                table: "InventoryItems",
                columns: new[] { "StoreId", "VariantId" },
                unique: true,
                filter: "[VariantId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_InventoryAdjustments_StoreId_ProductId_VariantId",
                table: "InventoryAdjustments",
                columns: new[] { "StoreId", "ProductId", "VariantId" });

            migrationBuilder.CreateIndex(
                name: "IX_CartItems_StoreId_ProductId_VariantId",
                table: "CartItems",
                columns: new[] { "StoreId", "ProductId", "VariantId" });

            migrationBuilder.CreateIndex(
                name: "UX_CartItems_StoreId_CartId_ProductId_Simple",
                table: "CartItems",
                columns: new[] { "StoreId", "CartId", "ProductId" },
                unique: true,
                filter: "[VariantId] IS NULL");

            migrationBuilder.CreateIndex(
                name: "UX_CartItems_StoreId_CartId_VariantId",
                table: "CartItems",
                columns: new[] { "StoreId", "CartId", "VariantId" },
                unique: true,
                filter: "[VariantId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UX_ProductOptions_StoreId_ProductId_NormalizedName",
                table: "ProductOptions",
                columns: new[] { "StoreId", "ProductId", "NormalizedName" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ProductVariantOptionValues_StoreId_ProductId_OptionId",
                table: "ProductVariantOptionValues",
                columns: new[] { "StoreId", "ProductId", "OptionId" });

            migrationBuilder.CreateIndex(
                name: "IX_ProductVariantOptionValues_StoreId_ProductId_VariantId",
                table: "ProductVariantOptionValues",
                columns: new[] { "StoreId", "ProductId", "VariantId" });

            migrationBuilder.CreateIndex(
                name: "UX_ProductVariantOptionValues_StoreId_VariantId_OptionId",
                table: "ProductVariantOptionValues",
                columns: new[] { "StoreId", "VariantId", "OptionId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_ProductVariants_StoreId_ProductId_CombinationKey",
                table: "ProductVariants",
                columns: new[] { "StoreId", "ProductId", "CombinationKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_ProductVariants_StoreId_Sku",
                table: "ProductVariants",
                columns: new[] { "StoreId", "Sku" },
                unique: true,
                filter: "[Sku] IS NOT NULL");

            migrationBuilder.AddForeignKey(
                name: "FK_CartItems_ProductVariants_StoreId_ProductId_VariantId",
                table: "CartItems",
                columns: new[] { "StoreId", "ProductId", "VariantId" },
                principalTable: "ProductVariants",
                principalColumns: new[] { "StoreId", "ProductId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_InventoryAdjustments_ProductVariants",
                table: "InventoryAdjustments",
                columns: new[] { "StoreId", "ProductId", "VariantId" },
                principalTable: "ProductVariants",
                principalColumns: new[] { "StoreId", "ProductId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_InventoryItems_ProductVariants_StoreId_ProductId_VariantId",
                table: "InventoryItems",
                columns: new[] { "StoreId", "ProductId", "VariantId" },
                principalTable: "ProductVariants",
                principalColumns: new[] { "StoreId", "ProductId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_OrderItems_ProductVariants_StoreId_ProductId_VariantId",
                table: "OrderItems",
                columns: new[] { "StoreId", "ProductId", "VariantId" },
                principalTable: "ProductVariants",
                principalColumns: new[] { "StoreId", "ProductId", "Id" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF EXISTS (SELECT 1 FROM [dbo].[ProductVariants])
                   OR EXISTS (SELECT 1 FROM [dbo].[ProductOptions])
                   OR EXISTS (SELECT 1 FROM [dbo].[ProductVariantOptionValues])
                   OR EXISTS (SELECT 1 FROM [dbo].[Products] WHERE [HasVariants] = 1)
                   OR EXISTS (SELECT 1 FROM [dbo].[InventoryItems] WHERE [VariantId] IS NOT NULL)
                   OR EXISTS (SELECT 1 FROM [dbo].[CartItems] WHERE [VariantId] IS NOT NULL)
                   OR EXISTS (SELECT 1 FROM [dbo].[OrderItems] WHERE [VariantId] IS NOT NULL)
                   OR EXISTS (SELECT 1 FROM [dbo].[InventoryAdjustments] WHERE [VariantId] IS NOT NULL)
                BEGIN
                    THROW 50001, 'Cannot rollback AddProductVariants migration while product variant, variant inventory, cart, order, or ledger records exist.', 1;
                END
                """);

            migrationBuilder.DropForeignKey(
                name: "FK_CartItems_ProductVariants_StoreId_ProductId_VariantId",
                table: "CartItems");

            migrationBuilder.DropForeignKey(
                name: "FK_InventoryAdjustments_ProductVariants",
                table: "InventoryAdjustments");

            migrationBuilder.DropForeignKey(
                name: "FK_InventoryItems_ProductVariants_StoreId_ProductId_VariantId",
                table: "InventoryItems");

            migrationBuilder.DropForeignKey(
                name: "FK_OrderItems_ProductVariants_StoreId_ProductId_VariantId",
                table: "OrderItems");

            migrationBuilder.DropTable(
                name: "ProductVariantOptionValues");

            migrationBuilder.DropTable(
                name: "ProductOptions");

            migrationBuilder.DropTable(
                name: "ProductVariants");

            migrationBuilder.DropIndex(
                name: "IX_OrderItems_StoreId_ProductId_VariantId",
                table: "OrderItems");

            migrationBuilder.DropIndex(
                name: "IX_InventoryItems_StoreId_ProductId_VariantId",
                table: "InventoryItems");

            migrationBuilder.DropIndex(
                name: "UX_InventoryItems_StoreId_ProductId_Simple",
                table: "InventoryItems");

            migrationBuilder.DropIndex(
                name: "UX_InventoryItems_StoreId_VariantId",
                table: "InventoryItems");

            migrationBuilder.DropIndex(
                name: "IX_InventoryAdjustments_StoreId_ProductId_VariantId",
                table: "InventoryAdjustments");

            migrationBuilder.DropIndex(
                name: "IX_CartItems_StoreId_ProductId_VariantId",
                table: "CartItems");

            migrationBuilder.DropIndex(
                name: "UX_CartItems_StoreId_CartId_ProductId_Simple",
                table: "CartItems");

            migrationBuilder.DropIndex(
                name: "UX_CartItems_StoreId_CartId_VariantId",
                table: "CartItems");

            migrationBuilder.DropColumn(
                name: "HasVariants",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "VariantId",
                table: "OrderItems");

            migrationBuilder.DropColumn(
                name: "VariantSummary",
                table: "OrderItems");

            migrationBuilder.DropColumn(
                name: "VariantId",
                table: "InventoryItems");

            migrationBuilder.DropColumn(
                name: "VariantId",
                table: "InventoryAdjustments");

            migrationBuilder.DropColumn(
                name: "VariantId",
                table: "CartItems");

            migrationBuilder.CreateIndex(
                name: "UX_InventoryItems_StoreId_ProductId",
                table: "InventoryItems",
                columns: new[] { "StoreId", "ProductId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_InventoryAdjustments_StoreId_ProductId",
                table: "InventoryAdjustments",
                columns: new[] { "StoreId", "ProductId" });

            migrationBuilder.CreateIndex(
                name: "IX_CartItems_StoreId_ProductId",
                table: "CartItems",
                columns: new[] { "StoreId", "ProductId" });

            migrationBuilder.CreateIndex(
                name: "UX_CartItems_StoreId_CartId_ProductId",
                table: "CartItems",
                columns: new[] { "StoreId", "CartId", "ProductId" },
                unique: true);
        }
    }
}
