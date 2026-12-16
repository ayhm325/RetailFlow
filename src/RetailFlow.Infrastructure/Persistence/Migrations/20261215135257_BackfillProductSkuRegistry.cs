using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RetailFlow.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class BackfillProductSkuRegistry : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF EXISTS
                (
                    SELECT 1 FROM
                    (
                        SELECT [StoreId], UPPER(LTRIM(RTRIM([Sku]))) AS [NormalizedSku]
                        FROM [Products] WHERE [Sku] IS NOT NULL AND LEN(LTRIM(RTRIM([Sku]))) > 0
                        UNION ALL
                        SELECT [StoreId], UPPER(LTRIM(RTRIM([Sku])))
                        FROM [ProductVariants] WHERE [Sku] IS NOT NULL AND LEN(LTRIM(RTRIM([Sku]))) > 0
                    ) AS [ExistingSkus]
                    GROUP BY [StoreId], [NormalizedSku] HAVING COUNT(*) > 1
                )
                    THROW 51000, 'Cannot backfill ProductSkuRegistry: duplicate product/variant SKUs already exist in a store.', 1;

                INSERT INTO [ProductSkuRegistry] ([StoreId], [NormalizedSku], [ProductId], [VariantId])
                SELECT source.[StoreId], source.[NormalizedSku], source.[ProductId], source.[VariantId]
                FROM
                (
                    SELECT [StoreId], UPPER(LTRIM(RTRIM([Sku]))) AS [NormalizedSku], [Id] AS [ProductId], CAST(NULL AS uniqueidentifier) AS [VariantId]
                    FROM [Products] WHERE [Sku] IS NOT NULL AND LEN(LTRIM(RTRIM([Sku]))) > 0
                    UNION ALL
                    SELECT [StoreId], UPPER(LTRIM(RTRIM([Sku]))), [ProductId], [Id]
                    FROM [ProductVariants] WHERE [Sku] IS NOT NULL AND LEN(LTRIM(RTRIM([Sku]))) > 0
                ) AS source
                WHERE NOT EXISTS
                (
                    SELECT 1 FROM [ProductSkuRegistry] AS registry
                    WHERE registry.[StoreId] = source.[StoreId] AND registry.[NormalizedSku] = source.[NormalizedSku]
                );

                EXEC(N'CREATE TRIGGER [dbo].[TR_Products_ProductSkuRegistry] ON [dbo].[Products]
                AFTER INSERT, UPDATE, DELETE AS
                BEGIN
                    SET NOCOUNT ON;
                    IF EXISTS (SELECT 1 FROM inserted) AND EXISTS (SELECT 1 FROM deleted) AND NOT UPDATE([Sku]) RETURN;
                    DELETE registry FROM [dbo].[ProductSkuRegistry] AS registry
                    INNER JOIN deleted AS oldRow ON oldRow.[StoreId] = registry.[StoreId] AND oldRow.[Id] = registry.[ProductId]
                    WHERE registry.[VariantId] IS NULL;
                    DELETE registry FROM [dbo].[ProductSkuRegistry] AS registry
                    INNER JOIN inserted AS newRow ON newRow.[StoreId] = registry.[StoreId] AND newRow.[Id] = registry.[ProductId]
                    WHERE registry.[VariantId] IS NULL;
                    INSERT INTO [dbo].[ProductSkuRegistry] ([StoreId], [NormalizedSku], [ProductId], [VariantId])
                    SELECT newRow.[StoreId], UPPER(LTRIM(RTRIM(newRow.[Sku]))), newRow.[Id], NULL
                    FROM inserted AS newRow
                    WHERE newRow.[Sku] IS NOT NULL AND LEN(LTRIM(RTRIM(newRow.[Sku]))) > 0;
                END');

                EXEC(N'CREATE TRIGGER [dbo].[TR_ProductVariants_ProductSkuRegistry] ON [dbo].[ProductVariants]
                AFTER INSERT, UPDATE, DELETE AS
                BEGIN
                    SET NOCOUNT ON;
                    IF EXISTS (SELECT 1 FROM inserted) AND EXISTS (SELECT 1 FROM deleted) AND NOT UPDATE([Sku]) RETURN;
                    DELETE registry FROM [dbo].[ProductSkuRegistry] AS registry
                    INNER JOIN deleted AS oldRow ON oldRow.[StoreId] = registry.[StoreId] AND oldRow.[ProductId] = registry.[ProductId] AND oldRow.[Id] = registry.[VariantId]
                    WHERE registry.[VariantId] IS NOT NULL;
                    DELETE registry FROM [dbo].[ProductSkuRegistry] AS registry
                    INNER JOIN inserted AS newRow ON newRow.[StoreId] = registry.[StoreId] AND newRow.[ProductId] = registry.[ProductId] AND newRow.[Id] = registry.[VariantId]
                    WHERE registry.[VariantId] IS NOT NULL;
                    INSERT INTO [dbo].[ProductSkuRegistry] ([StoreId], [NormalizedSku], [ProductId], [VariantId])
                    SELECT newRow.[StoreId], UPPER(LTRIM(RTRIM(newRow.[Sku]))), newRow.[ProductId], newRow.[Id]
                    FROM inserted AS newRow
                    WHERE newRow.[Sku] IS NOT NULL AND LEN(LTRIM(RTRIM(newRow.[Sku]))) > 0;
                END');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The registry is also written by live application paths after this backfill.
            // Retaining the entries is safer than deleting ownership data on rollback.
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS [dbo].[TR_ProductVariants_ProductSkuRegistry]; DROP TRIGGER IF EXISTS [dbo].[TR_Products_ProductSkuRegistry];");
        }
    }
}
