using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailFlow.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class EnforceUniqueProductImageSortOrder : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Preserve every image and its relative order while deterministically closing gaps/duplicates.
            migrationBuilder.Sql("""
                ;WITH RankedImages AS
                (
                    SELECT [Id], [SortOrder],
                           ROW_NUMBER() OVER (PARTITION BY [StoreId], [ProductId] ORDER BY [SortOrder], [Id]) - 1 AS [NewSortOrder]
                    FROM [ProductImages]
                )
                UPDATE [images]
                SET [SortOrder] = [ranked].[NewSortOrder]
                FROM [ProductImages] AS [images]
                INNER JOIN [RankedImages] AS [ranked] ON [ranked].[Id] = [images].[Id]
                WHERE [images].[SortOrder] <> [ranked].[NewSortOrder];
                """);

            migrationBuilder.CreateIndex(
                name: "UX_ProductImages_StoreId_ProductId_SortOrder",
                table: "ProductImages",
                columns: new[] { "StoreId", "ProductId", "SortOrder" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UX_ProductImages_StoreId_ProductId_SortOrder",
                table: "ProductImages");
        }
    }
}
