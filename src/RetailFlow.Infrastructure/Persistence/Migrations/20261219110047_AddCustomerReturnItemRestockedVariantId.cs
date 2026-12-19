using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailFlow.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCustomerReturnItemRestockedVariantId : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "RestockedVariantId",
                table: "CustomerReturnItems",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_CustomerReturnItems_StoreId_ProductId_RestockedVariantId",
                table: "CustomerReturnItems",
                columns: new[] { "StoreId", "ProductId", "RestockedVariantId" });

            migrationBuilder.AddForeignKey(
                name: "FK_CustomerReturnItems_RestockedVariants_StoreId_ProductId_RestockedVariantId",
                table: "CustomerReturnItems",
                columns: new[] { "StoreId", "ProductId", "RestockedVariantId" },
                principalTable: "ProductVariants",
                principalColumns: new[] { "StoreId", "ProductId", "Id" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_CustomerReturnItems_RestockedVariants_StoreId_ProductId_RestockedVariantId",
                table: "CustomerReturnItems");

            migrationBuilder.DropIndex(
                name: "IX_CustomerReturnItems_StoreId_ProductId_RestockedVariantId",
                table: "CustomerReturnItems");

            migrationBuilder.DropColumn(
                name: "RestockedVariantId",
                table: "CustomerReturnItems");
        }
    }
}
