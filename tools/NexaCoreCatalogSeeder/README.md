# NexaCore Catalog Seeder

This tool imports the catalog data in `data/nexacore-catalog-seed.json` into the existing NexaCore store using RetailFlow's `IMerchantCatalogService` and EF Core model. It does not create a store, apply EF migrations, upload product images, or publish products.

## Current seed contents

- 356 products: 245 collected from public listing pages and 111 generated demo records.
- 41 categories and 89 brands.
- 530 structured specifications across 260 products.
- Product SKUs keep the source distinction: `WA-REF-*` for collected listings and `DEMO-*` for generated examples.
- All imported products are created as `Draft`.
- `InitialOnHand` is `0` for every imported product. The quantities in the source bundle are not authoritative inventory.
- Product images are empty because the source bundle has no product image URLs.

The unmodified source bundle is retained under `data/source-catalog/` for reference, including its extra fields that the current Product model cannot persist. The 245 collected records are a development data snapshot, not a first-party store export. Review names, prices, specifications, and availability before publishing. The 111 `DEMO-*` products contain generated example data and must not be treated as real listings.

## Fields mapped to the current RetailFlow model

The importer maps category, name, description, SKU, JOD price, compare-at price, brand, featured flag, and structured specifications. The current `Product` model does not persist a product slug, tags, short description as a separate field, condition, source URL, source snapshot, data origin, or `is_new`; those fields are not imported. Source distinction is retained only through the SKU prefixes.

## Preconditions

1. Use a **Development database only**. Back up any local database that contains data you need.
2. The store with slug `nexacore` must already exist and be `Active`.
3. The store currency must be `JOD`.
4. Apply pending EF Core migrations before running the seeder.
5. Required brands that are already inactive cause a preflight stop; the tool does not reactivate merchant-disabled brands.
6. Verify that `RETAILFLOW_CONNECTION` points to the intended local development database. The tool requires `DOTNET_ENVIRONMENT=Development`; it refuses to run in other environments. It still cannot independently identify whether the configured SQL Server is a production server, so verify the connection string.

## PowerShell

From the repository root:

```powershell
$env:DOTNET_ENVIRONMENT = "Development"
$env:ASPNETCORE_ENVIRONMENT = "Development"
$env:RETAILFLOW_CONNECTION = "Server=localhost;Database=RetailFlowProduct;Trusted_Connection=True;Encrypt=True;TrustServerCertificate=True;MultipleActiveResultSets=True"

dotnet ef database update `
  --project src/RetailFlow.Infrastructure `
  --startup-project src/RetailFlow.Api `
  --context RetailFlowDbContext

dotnet run --project tools/NexaCoreCatalogSeeder/NexaCoreCatalogSeeder.csproj
```

Replace the connection string only with the connection string for your own local development SQL Server. Do not paste credentials into source files or commit them.

## After import

1. Check the seeder summary and confirm the counts.
2. Open the Merchant Catalog and review the imported Draft products.
3. Add licensed product images and correct any uncertain product details.
4. Set real inventory quantities through the inventory workflow.
5. Publish only the products that have been reviewed.

The seeder reuses an existing product when the same `(StoreId, SKU)` is found; it does not update that product's name, price, description, specifications, or images. Therefore it is safe to rerun for missing SKUs, but it is not a product-update/synchronization tool.
