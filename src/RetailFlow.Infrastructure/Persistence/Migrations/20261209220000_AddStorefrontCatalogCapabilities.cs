using System;
using Microsoft.EntityFrameworkCore.Migrations;

namespace RetailFlow.Infrastructure.Persistence.Migrations;

/// <summary>
/// Reconciles the electronics catalog base migration with the current store catalog model.
/// The previous migration already created Brands, ProductSpecifications, category hierarchy,
/// Product.BrandId, and the legacy Products.RegularPrice column.
/// </summary>
public sealed partial class AddStorefrontCatalogCapabilities : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Remove indexes from the earlier catalog shape that are replaced by the current ones.
        migrationBuilder.DropIndex(
            name: "IX_Categories_StoreId_IsActive_SortOrder_Id",
            table: "Categories");
        migrationBuilder.DropIndex(
            name: "IX_Categories_StoreId_ParentCategoryId_SortOrder",
            table: "Categories");
        migrationBuilder.DropIndex(
            name: "IX_Brands_StoreId_IsActive_SortOrder_Id",
            table: "Brands");
        migrationBuilder.DropIndex(
            name: "UX_Brands_StoreId_Slug",
            table: "Brands");
        migrationBuilder.DropIndex(
            name: "IX_Products_StoreId_BrandId_Status",
            table: "Products");
        migrationBuilder.DropIndex(
            name: "IX_ProductSpecifications_StoreId_ProductId_GroupName_SortOrder_Id",
            table: "ProductSpecifications");
        migrationBuilder.DropIndex(
            name: "IX_ProductSpecifications_StoreId_NormalizedName_NormalizedValue",
            table: "ProductSpecifications");

        // Current EF model does not persist normalized specification shadow columns.
        // Drop the legacy index first, then the two required columns that would otherwise
        // prevent INSERTs when EF writes a ProductSpecification.
        migrationBuilder.DropColumn(name: "NormalizedName", table: "ProductSpecifications");
        migrationBuilder.DropColumn(name: "NormalizedValue", table: "ProductSpecifications");

        // Replace the legacy ProductSpecifications cascade behavior with the current Restrict behavior.
        migrationBuilder.DropForeignKey(
            name: "FK_ProductSpecifications_Products_StoreId_ProductId",
            table: "ProductSpecifications");

        // RegularPrice was added by AddElectronicsCatalogTemplate. Preserve its values by renaming it.
        // Refuse ambiguous legacy values instead of silently discarding/rewriting them.
        migrationBuilder.Sql(
            """
            IF EXISTS
            (
                SELECT 1
                FROM dbo.Products
                WHERE RegularPrice IS NOT NULL AND RegularPrice <= Price
            )
                THROW 51000, 'Cannot migrate RegularPrice to CompareAtPrice: one or more values are not greater than Price. Correct those rows first.', 1;
            """);

        migrationBuilder.DropCheckConstraint(
            name: "CK_Products_RegularPrice_NotBelowPrice",
            table: "Products");

        migrationBuilder.RenameColumn(
            name: "RegularPrice",
            table: "Products",
            newName: "CompareAtPrice");

        migrationBuilder.AddColumn<bool>(
            name: "IsFeatured",
            table: "Products",
            type: "bit",
            nullable: false,
            defaultValue: false);

        // Expand fields to match current Domain validation limits.
        migrationBuilder.AlterColumn<string>(
            name: "Slug",
            table: "Brands",
            type: "nvarchar(120)",
            maxLength: 120,
            nullable: false,
            oldClrType: typeof(string),
            oldType: "nvarchar(100)",
            oldMaxLength: 100);

        migrationBuilder.Sql(
            """
            IF EXISTS
            (
                SELECT 1
                FROM dbo.Brands
                WHERE LogoUrl IS NOT NULL AND LEN(LogoUrl) > 1000
            )
                THROW 51005, 'Cannot reduce Brands.LogoUrl to 1000 characters because existing values exceed the limit.', 1;
            """);

        migrationBuilder.AlterColumn<string>(
            name: "LogoUrl",
            table: "Brands",
            type: "nvarchar(1000)",
            maxLength: 1000,
            nullable: true,
            oldClrType: typeof(string),
            oldType: "nvarchar(2048)",
            oldMaxLength: 2048,
            oldNullable: true);

        migrationBuilder.Sql(
            """
            IF EXISTS
            (
                SELECT 1
                FROM dbo.Categories
                WHERE ImageUrl IS NOT NULL AND LEN(ImageUrl) > 1000
            )
                THROW 51001, 'Cannot reduce Categories.ImageUrl to 1000 characters because existing values exceed the limit.', 1;
            """);

        migrationBuilder.AlterColumn<string>(
            name: "ImageUrl",
            table: "Categories",
            type: "nvarchar(1000)",
            maxLength: 1000,
            nullable: true,
            oldClrType: typeof(string),
            oldType: "nvarchar(2048)",
            oldMaxLength: 2048,
            oldNullable: true);

        migrationBuilder.AlterColumn<string>(
            name: "Warranty",
            table: "Products",
            type: "nvarchar(200)",
            maxLength: 200,
            nullable: true,
            oldClrType: typeof(string),
            oldType: "nvarchar(150)",
            oldMaxLength: 150,
            oldNullable: true);

        migrationBuilder.AlterColumn<string>(
            name: "GroupName",
            table: "ProductSpecifications",
            type: "nvarchar(100)",
            maxLength: 100,
            nullable: false,
            oldClrType: typeof(string),
            oldType: "nvarchar(80)",
            oldMaxLength: 80);

        // Add constraints from the current model.
        migrationBuilder.AddCheckConstraint(
            name: "CK_Brands_SortOrder_NonNegative",
            table: "Brands",
            sql: "[SortOrder] >= 0");

        migrationBuilder.AddCheckConstraint(
            name: "CK_Categories_SortOrder_NonNegative",
            table: "Categories",
            sql: "[SortOrder] >= 0");

        migrationBuilder.AddCheckConstraint(
            name: "CK_ProductSpecifications_SortOrder_NonNegative",
            table: "ProductSpecifications",
            sql: "[SortOrder] >= 0");

        migrationBuilder.AddCheckConstraint(
            name: "CK_Products_CompareAtPrice_GreaterThanPrice",
            table: "Products",
            sql: "[CompareAtPrice] IS NULL OR [CompareAtPrice] > [Price]");

        migrationBuilder.AddForeignKey(
            name: "FK_ProductSpecifications_Products_StoreId_ProductId",
            table: "ProductSpecifications",
            columns: new[] { "StoreId", "ProductId" },
            principalTable: "Products",
            principalColumns: new[] { "StoreId", "Id" },
            onDelete: ReferentialAction.Restrict);

        // Indexes aligned to the current EF configurations.
        migrationBuilder.CreateIndex(
            name: "IX_Categories_StoreId_ParentCategoryId_IsActive_SortOrder_Id",
            table: "Categories",
            columns: new[] { "StoreId", "ParentCategoryId", "IsActive", "SortOrder", "Id" });

        migrationBuilder.CreateIndex(
            name: "UX_Brands_StoreId_Slug",
            table: "Brands",
            columns: new[] { "StoreId", "Slug" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Brands_StoreId_IsActive_SortOrder_Name_Id",
            table: "Brands",
            columns: new[] { "StoreId", "IsActive", "SortOrder", "Name", "Id" });

        migrationBuilder.CreateIndex(
            name: "IX_Products_StoreId_BrandId_Status_Id",
            table: "Products",
            columns: new[] { "StoreId", "BrandId", "Status", "Id" });

        migrationBuilder.CreateIndex(
            name: "IX_Products_StoreId_Status_IsFeatured_CreatedAtUtc_Id",
            table: "Products",
            columns: new[] { "StoreId", "Status", "IsFeatured", "CreatedAtUtc", "Id" },
            descending: new[] { false, false, false, true, false });

        migrationBuilder.CreateIndex(
            name: "IX_ProductSpecifications_StoreId_ProductId_GroupName_SortOrder_Id",
            table: "ProductSpecifications",
            columns: new[] { "StoreId", "ProductId", "GroupName", "SortOrder", "Id" });

        migrationBuilder.CreateIndex(
            name: "UX_ProductSpecifications_StoreId_ProductId_GroupName_Name",
            table: "ProductSpecifications",
            columns: new[] { "StoreId", "ProductId", "GroupName", "Name" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_ProductSpecifications_StoreId_GroupName_Name_Value",
            table: "ProductSpecifications",
            columns: new[] { "StoreId", "GroupName", "Name", "Value" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_Categories_StoreId_ParentCategoryId_IsActive_SortOrder_Id",
            table: "Categories");
        migrationBuilder.DropIndex(
            name: "IX_Brands_StoreId_IsActive_SortOrder_Name_Id",
            table: "Brands");
        migrationBuilder.DropIndex(
            name: "UX_Brands_StoreId_Slug",
            table: "Brands");
        migrationBuilder.DropIndex(
            name: "IX_ProductSpecifications_StoreId_ProductId_GroupName_SortOrder_Id",
            table: "ProductSpecifications");
        migrationBuilder.DropIndex(
            name: "IX_Products_StoreId_BrandId_Status_Id",
            table: "Products");
        migrationBuilder.DropIndex(
            name: "IX_Products_StoreId_Status_IsFeatured_CreatedAtUtc_Id",
            table: "Products");
        migrationBuilder.DropIndex(
            name: "UX_ProductSpecifications_StoreId_ProductId_GroupName_Name",
            table: "ProductSpecifications");
        migrationBuilder.DropIndex(
            name: "IX_ProductSpecifications_StoreId_GroupName_Name_Value",
            table: "ProductSpecifications");

        migrationBuilder.DropForeignKey(
            name: "FK_ProductSpecifications_Products_StoreId_ProductId",
            table: "ProductSpecifications");

        migrationBuilder.DropCheckConstraint("CK_Brands_SortOrder_NonNegative", "Brands");
        migrationBuilder.DropCheckConstraint("CK_Categories_SortOrder_NonNegative", "Categories");
        migrationBuilder.DropCheckConstraint("CK_ProductSpecifications_SortOrder_NonNegative", "ProductSpecifications");
        migrationBuilder.DropCheckConstraint("CK_Products_CompareAtPrice_GreaterThanPrice", "Products");

        migrationBuilder.DropColumn(name: "IsFeatured", table: "Products");

        migrationBuilder.RenameColumn(
            name: "CompareAtPrice",
            table: "Products",
            newName: "RegularPrice");

        migrationBuilder.AddCheckConstraint(
            name: "CK_Products_RegularPrice_NotBelowPrice",
            table: "Products",
            sql: "[RegularPrice] IS NULL OR [RegularPrice] >= [Price]");

        // Restore the normalized columns required by the base migration.
        migrationBuilder.AddColumn<string>(
            name: "NormalizedName",
            table: "ProductSpecifications",
            type: "nvarchar(100)",
            maxLength: 100,
            nullable: true);
        migrationBuilder.AddColumn<string>(
            name: "NormalizedValue",
            table: "ProductSpecifications",
            type: "nvarchar(500)",
            maxLength: 500,
            nullable: true);

        migrationBuilder.Sql(
            """
            UPDATE dbo.ProductSpecifications
            SET NormalizedName = UPPER(LTRIM(RTRIM(Name))),
                NormalizedValue = UPPER(LTRIM(RTRIM(Value)));
            """);

        migrationBuilder.AlterColumn<string>(
            name: "NormalizedName",
            table: "ProductSpecifications",
            type: "nvarchar(100)",
            maxLength: 100,
            nullable: false,
            oldClrType: typeof(string),
            oldType: "nvarchar(100)",
            oldMaxLength: 100,
            oldNullable: true);

        migrationBuilder.AlterColumn<string>(
            name: "NormalizedValue",
            table: "ProductSpecifications",
            type: "nvarchar(500)",
            maxLength: 500,
            nullable: false,
            oldClrType: typeof(string),
            oldType: "nvarchar(500)",
            oldMaxLength: 500,
            oldNullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_ProductSpecifications_StoreId_NormalizedName_NormalizedValue",
            table: "ProductSpecifications",
            columns: new[] { "StoreId", "NormalizedName", "NormalizedValue" });

        migrationBuilder.AddForeignKey(
            name: "FK_ProductSpecifications_Products_StoreId_ProductId",
            table: "ProductSpecifications",
            columns: new[] { "StoreId", "ProductId" },
            principalTable: "Products",
            principalColumns: new[] { "StoreId", "Id" },
            onDelete: ReferentialAction.Cascade);

        // Restore indexes and lengths from AddElectronicsCatalogTemplate.
        migrationBuilder.CreateIndex(
            name: "IX_Categories_StoreId_IsActive_SortOrder_Id",
            table: "Categories",
            columns: new[] { "StoreId", "IsActive", "SortOrder", "Id" });
        migrationBuilder.CreateIndex(
            name: "IX_Categories_StoreId_ParentCategoryId_SortOrder",
            table: "Categories",
            columns: new[] { "StoreId", "ParentCategoryId", "SortOrder" });
        migrationBuilder.CreateIndex(
            name: "IX_Brands_StoreId_IsActive_SortOrder_Id",
            table: "Brands",
            columns: new[] { "StoreId", "IsActive", "SortOrder", "Id" });
        migrationBuilder.CreateIndex(
            name: "IX_Products_StoreId_BrandId_Status",
            table: "Products",
            columns: new[] { "StoreId", "BrandId", "Status" });

        migrationBuilder.Sql(
            """
            IF EXISTS (SELECT 1 FROM dbo.Brands WHERE LEN(Slug) > 100)
                THROW 51002, 'Cannot downgrade Brands.Slug: values exceed 100 characters.', 1;
            IF EXISTS (SELECT 1 FROM dbo.Products WHERE Warranty IS NOT NULL AND LEN(Warranty) > 150)
                THROW 51003, 'Cannot downgrade Products.Warranty: values exceed 150 characters.', 1;
            IF EXISTS (SELECT 1 FROM dbo.ProductSpecifications WHERE LEN(GroupName) > 80)
                THROW 51004, 'Cannot downgrade ProductSpecifications.GroupName: values exceed 80 characters.', 1;
            """);

        migrationBuilder.AlterColumn<string>(
            name: "Slug",
            table: "Brands",
            type: "nvarchar(100)",
            maxLength: 100,
            nullable: false,
            oldClrType: typeof(string),
            oldType: "nvarchar(120)",
            oldMaxLength: 120);

        migrationBuilder.AlterColumn<string>(
            name: "LogoUrl",
            table: "Brands",
            type: "nvarchar(2048)",
            maxLength: 2048,
            nullable: true,
            oldClrType: typeof(string),
            oldType: "nvarchar(1000)",
            oldMaxLength: 1000,
            oldNullable: true);

        migrationBuilder.AlterColumn<string>(
            name: "ImageUrl",
            table: "Categories",
            type: "nvarchar(2048)",
            maxLength: 2048,
            nullable: true,
            oldClrType: typeof(string),
            oldType: "nvarchar(1000)",
            oldMaxLength: 1000,
            oldNullable: true);

        migrationBuilder.AlterColumn<string>(
            name: "Warranty",
            table: "Products",
            type: "nvarchar(150)",
            maxLength: 150,
            nullable: true,
            oldClrType: typeof(string),
            oldType: "nvarchar(200)",
            oldMaxLength: 200,
            oldNullable: true);

        migrationBuilder.AlterColumn<string>(
            name: "GroupName",
            table: "ProductSpecifications",
            type: "nvarchar(80)",
            maxLength: 80,
            nullable: false,
            oldClrType: typeof(string),
            oldType: "nvarchar(100)",
            oldMaxLength: 100);

        migrationBuilder.CreateIndex(
            name: "UX_Brands_StoreId_Slug",
            table: "Brands",
            columns: new[] { "StoreId", "Slug" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_ProductSpecifications_StoreId_ProductId_GroupName_SortOrder_Id",
            table: "ProductSpecifications",
            columns: new[] { "StoreId", "ProductId", "GroupName", "SortOrder", "Id" });
    }
}
