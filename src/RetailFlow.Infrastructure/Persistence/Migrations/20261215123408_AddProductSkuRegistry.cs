using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailFlow.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddProductSkuRegistry : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ProductSkuRegistry",
                columns: table => new
                {
                    StoreId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    NormalizedSku = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    ProductId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    VariantId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProductSkuRegistry", x => new { x.StoreId, x.NormalizedSku });
                    table.CheckConstraint("CK_ProductSkuRegistry_Owner", "[ProductId] <> '00000000-0000-0000-0000-000000000000'");
                    table.ForeignKey(
                        name: "FK_ProductSkuRegistry_ProductVariants",
                        columns: x => new { x.StoreId, x.ProductId, x.VariantId },
                        principalTable: "ProductVariants",
                        principalColumns: new[] { "StoreId", "ProductId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ProductSkuRegistry_Products",
                        columns: x => new { x.StoreId, x.ProductId },
                        principalTable: "Products",
                        principalColumns: new[] { "StoreId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ProductSkuRegistry_StoreId_ProductId_VariantId",
                table: "ProductSkuRegistry",
                columns: new[] { "StoreId", "ProductId", "VariantId" });

            migrationBuilder.CreateIndex(
                name: "UX_ProductSkuRegistry_ProductOwner",
                table: "ProductSkuRegistry",
                columns: new[] { "StoreId", "ProductId" },
                unique: true,
                filter: "[VariantId] IS NULL");

            migrationBuilder.CreateIndex(
                name: "UX_ProductSkuRegistry_VariantOwner",
                table: "ProductSkuRegistry",
                columns: new[] { "StoreId", "VariantId" },
                unique: true,
                filter: "[VariantId] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ProductSkuRegistry");
        }
    }
}
