using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Infrastructure;
using RetailFlow.Infrastructure.Persistence;

#nullable disable

namespace RetailFlow.Infrastructure.Persistence.Migrations;

/// <summary>
/// Adds tenant-scoped product brands, hierarchical catalog categories, prices and structured product specifications.
/// </summary>
[DbContext(typeof(RetailFlowDbContext))]
[Migration("20261209200000_AddElectronicsCatalogTemplate")]
public partial class AddElectronicsCatalogTemplate : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "ParentCategoryId", table: "Categories", type: "uniqueidentifier", nullable: true);
        migrationBuilder.AddColumn<string>(
            name: "NameAr", table: "Categories", type: "nvarchar(150)", maxLength: 150, nullable: true);
        migrationBuilder.AddColumn<string>(
            name: "Description", table: "Categories", type: "nvarchar(500)", maxLength: 500, nullable: true);
        migrationBuilder.AddColumn<string>(
            name: "ImageUrl", table: "Categories", type: "nvarchar(2048)", maxLength: 2048, nullable: true);
        migrationBuilder.AddColumn<string>(
            name: "IconKey", table: "Categories", type: "nvarchar(80)", maxLength: 80, nullable: true);

        migrationBuilder.CreateTable(
            name: "Brands",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                StoreId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Name = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                Slug = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                Description = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                LogoUrl = table.Column<string>(type: "nvarchar(2048)", maxLength: 2048, nullable: true),
                IsActive = table.Column<bool>(type: "bit", nullable: false),
                SortOrder = table.Column<int>(type: "int", nullable: false),
                RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Brands", x => x.Id);
                table.UniqueConstraint("AK_Brands_StoreId_Id", x => new { x.StoreId, x.Id });
                table.ForeignKey(
                    name: "FK_Brands_Stores_StoreId",
                    column: x => x.StoreId,
                    principalTable: "Stores",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.AddColumn<Guid>(name: "BrandId", table: "Products", type: "uniqueidentifier", nullable: true);
        migrationBuilder.AddColumn<decimal>(name: "RegularPrice", table: "Products", type: "decimal(19,4)", precision: 19, scale: 4, nullable: true);
        migrationBuilder.AddColumn<string>(name: "Warranty", table: "Products", type: "nvarchar(150)", maxLength: 150, nullable: true);

        migrationBuilder.CreateTable(
            name: "ProductSpecifications",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                StoreId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ProductId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                GroupName = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                NormalizedName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                Value = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                NormalizedValue = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                SortOrder = table.Column<int>(type: "int", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ProductSpecifications", x => x.Id);
                table.UniqueConstraint("AK_ProductSpecifications_StoreId_Id", x => new { x.StoreId, x.Id });
                table.ForeignKey(
                    name: "FK_ProductSpecifications_Products_StoreId_ProductId",
                    columns: x => new { x.StoreId, x.ProductId },
                    principalTable: "Products",
                    principalColumns: new[] { "StoreId", "Id" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.AddCheckConstraint(
            name: "CK_Products_RegularPrice_NotBelowPrice",
            table: "Products",
            sql: "[RegularPrice] IS NULL OR [RegularPrice] >= [Price]");

        migrationBuilder.AddForeignKey(
            name: "FK_Categories_Categories_StoreId_ParentCategoryId",
            table: "Categories",
            columns: new[] { "StoreId", "ParentCategoryId" },
            principalTable: "Categories",
            principalColumns: new[] { "StoreId", "Id" },
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "FK_Products_Brands_StoreId_BrandId",
            table: "Products",
            columns: new[] { "StoreId", "BrandId" },
            principalTable: "Brands",
            principalColumns: new[] { "StoreId", "Id" },
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.CreateIndex("IX_Categories_StoreId_ParentCategoryId_SortOrder", "Categories", new[] { "StoreId", "ParentCategoryId", "SortOrder" });
        migrationBuilder.CreateIndex("UX_Brands_StoreId_Slug", "Brands", new[] { "StoreId", "Slug" }, unique: true);
        migrationBuilder.CreateIndex("IX_Brands_StoreId_IsActive_SortOrder_Id", "Brands", new[] { "StoreId", "IsActive", "SortOrder", "Id" });
        migrationBuilder.CreateIndex("IX_Products_StoreId_BrandId_Status", "Products", new[] { "StoreId", "BrandId", "Status" });
        migrationBuilder.CreateIndex("IX_ProductSpecifications_StoreId_ProductId_GroupName_SortOrder_Id", "ProductSpecifications", new[] { "StoreId", "ProductId", "GroupName", "SortOrder", "Id" });
        migrationBuilder.CreateIndex("IX_ProductSpecifications_StoreId_NormalizedName_NormalizedValue", "ProductSpecifications", new[] { "StoreId", "NormalizedName", "NormalizedValue" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey("FK_Categories_Categories_StoreId_ParentCategoryId", "Categories");
        migrationBuilder.DropForeignKey("FK_Products_Brands_StoreId_BrandId", "Products");
        migrationBuilder.DropCheckConstraint("CK_Products_RegularPrice_NotBelowPrice", "Products");
        migrationBuilder.DropTable("ProductSpecifications");
        migrationBuilder.DropIndex("IX_Categories_StoreId_ParentCategoryId_SortOrder", "Categories");
        migrationBuilder.DropIndex("IX_Products_StoreId_BrandId_Status", "Products");
        migrationBuilder.DropColumn("BrandId", "Products");
        migrationBuilder.DropColumn("RegularPrice", "Products");
        migrationBuilder.DropColumn("Warranty", "Products");
        migrationBuilder.DropTable("Brands");
        migrationBuilder.DropColumn("ParentCategoryId", "Categories");
        migrationBuilder.DropColumn("NameAr", "Categories");
        migrationBuilder.DropColumn("Description", "Categories");
        migrationBuilder.DropColumn("ImageUrl", "Categories");
        migrationBuilder.DropColumn("IconKey", "Categories");
    }
}
