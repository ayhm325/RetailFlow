# White Angel Reference Rebuild — Full-Stack Delivery Notes

## Scope delivered in this pass

### Storefront / React

- NexaCore header is scoped to the light blue/white retail presentation.
- The extra NexaCore utility strip is hidden; the header is reduced to the two reference rows.
- Search uses a wide pill input and blue action button.
- Header action order is Wishlist → Compare → Cart → Account, with cart quantity and account identity shown.
- The horizontal category rail is category-only, contains all root categories, and supports scrolling.
- Mega menu fallback includes the complete 19-root / 19-child navigation tree and a popular-brand fallback for an unseeded first render.
- Homepage order is Hero → Campaign Banner → Explore Categories → Best Offers → Shop by Brand → New Arrivals.
- Categories and brands are horizontal rails; offers and new arrivals use the existing product rails.
- Added original NexaCore hero imagery for gaming and monitor scenes. No White Angel logo, source code, proprietary banner, or product photograph is embedded.
- Product cards use a cleaner image-first 1:1 presentation, discount/availability metadata, save/compare tools, and a primary cart action.
- Category, brand, product detail, compare, wishlist, cart, checkout, account, order detail and information routes remain present.

### Catalog / EF Core / Database

- Existing catalog model from the prior package remains: store-scoped Brands, hierarchical Categories, Product BrandId, CompareAtPrice, IsFeatured, Warranty, and structured ProductSpecifications.
- The NexaCore seed data now contains 41 categories, 89 brands, and 356 Draft products: 245 public-listing snapshot records (`WA-REF-*`) plus 111 generated demo records (`DEMO-*`).
- All products are imported with zero on-hand inventory and no images; the source bundle contains no product image URLs and its stock values are not treated as authoritative. Review details, add licensed images, enter real inventory, and publish only approved products.
- The current Product model does not persist source slug/tags/source URLs/data-origin metadata; the SKU prefix is the retained distinction between collected and generated records.
- Category/brand seeding remains idempotent and preserves order records and existing product foreign-key relationships. Product SKU matches are reused, not updated.

### Order lifecycle / public tracking

- Existing order, fulfillment, COD collection, delivery retry and pickup state machines are unchanged.
- Checkout now collects a contact phone and stores it on the order (`Orders.CustomerPhone`, nullable `nvarchar(24)` for backward compatibility).
- The authenticated customer/merchant order DTO includes the phone for fulfillment communication; merchant order details display a `tel:` action.
- Added `POST /api/stores/{slug}/orders/track` for order-number + phone verification.
- Public tracking is store-scoped, rate-limited by store/IP, uses `no-store` response caching, normalizes Jordan local/international phone formats (including Arabic-Indic digits), and returns only order/fulfillment/payment states, timestamps, total, status history and delivery-attempt states. It never returns address, contact phone, customer identity, line items, or internal delivery failure notes.
- Missing order and phone mismatch both return 404.
- Track Order UI shows received, confirmed, preparing, dispatch/pickup, delivery/pickup completion, payment status, status history and delivery attempts.

## New migration

`20261209233500_AddOrderCustomerPhoneForPublicTracking`

Adds nullable `Orders.CustomerPhone` (`nvarchar(24)`). It is ordered after the catalog migration. The migration and model snapshot are included.

Apply all pending migrations using:

```powershell
dotnet ef database update `
  --project src/RetailFlow.Infrastructure `
  --startup-project src/RetailFlow.Api `
  --context RetailFlowDbContext
```

Then import the NexaCore catalog (categories, brands, and Draft products) using the instructions in `tools/NexaCoreCatalogSeeder/README.md`:

```powershell
dotnet run --project tools/NexaCoreCatalogSeeder/NexaCoreCatalogSeeder.csproj
```

## Verification boundary

- Validated the catalog seed JSON: 356 unique SKUs, all product category/brand references resolve, 530 specifications across 260 products, no specification exceeds current domain limits, and every imported product starts with zero inventory and no images. The seeder requires `DOTNET_ENVIRONMENT=Development` and refuses non-Development environments and preflights inactive required brands. The original source files are retained under `tools/NexaCoreCatalogSeeder/data/source-catalog/`.
- Added a SQL integration test for valid phone tracking, wrong-phone 404 behavior, no-store cache headers, and PII non-disclosure.
- A full .NET build / EF migration execution / SQL import / integration test run was not possible in this packaging environment because `dotnet` is not installed here. The edited project has not been connected to or written into the user’s SQL Server database.
- Full Vite/TypeScript typecheck and production build were not run because `web/node_modules` is absent and the available Node runtime is below the repository's pinned Node 24.22.1.
- Run `dotnet build RetailFlow.slnx`, `dotnet test RetailFlow.slnx`, and the web typecheck/test/build scripts on the user's machine before treating runtime verification as complete.

## Asset / IP note

The project recreates the public storefront's broad layout, page patterns, taxonomy, and interactions. It does not copy White Angel's logo, proprietary campaign art, private source code, or product photography. Use product images and brand marks that the store owns or is licensed to display.
