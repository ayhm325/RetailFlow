# EF Core Migration Reconciliation

## Starting state evidenced by the developer's logs

- `20261209200000_AddElectronicsCatalogTemplate` was applied successfully.
- `20261209213000_AddProductBrandAndSalePricing` was pending and failed because it tried to add `Products.RegularPrice`, which the preceding migration already added.
- `20261209220000_AddStorefrontCatalogCapabilities` and `20261209233500_AddOrderCustomerPhoneForPublicTracking` were still pending.

## Source correction

- The `20261209213000` migration is now a no-op compatibility bridge. It no longer adds denormalized `BrandName` / `BrandSlug` columns or tries to add `RegularPrice` again. The current model uses `BrandId` and the `Brands` relation.
- The `20261209220000` migration now reconciles the schema made by the applied base migration with the current model instead of recreating `Brands`, `ProductSpecifications`, `ParentCategoryId`, `BrandId`, or `Warranty`.
- The migration renames the already-created `Products.RegularPrice` column to `CompareAtPrice`, preserving its data. It refuses to continue if existing values are not greater than `Price`.
- It removes old persisted ProductSpecification normalized columns which the current model intentionally computes in memory; this prevents future inserts failing on unmapped non-nullable columns.
- It updates the ProductSpecifications FK from Cascade to Restrict, adds only missing indexes/check constraints, and aligns lengths.
- The Brand test now passes `description:` by name rather than accidentally passing a description as `logoUrl`.

## Apply

The existing DB already has migration `20261209200000` recorded. Do NOT roll it back and do NOT drop the database. Replace the two pending migration source files, then run:

```powershell
dotnet clean RetailFlow.slnx
dotnet build RetailFlow.slnx
dotnet ef migrations list --project src/RetailFlow.Infrastructure --startup-project src/RetailFlow.Api --context RetailFlowDbContext
dotnet ef database update --project src/RetailFlow.Infrastructure --startup-project src/RetailFlow.Api --context RetailFlowDbContext
```

The update will apply the no-op bridge, then the reconciled catalog delta, then the OrderCustomerPhone migration.

After update, inspect `__EFMigrationsHistory` and `Products.CompareAtPrice` / `Categories.ParentCategoryId`. Never manually add/drop `RegularPrice` or edit `__EFMigrationsHistory` to work around this conflict.
