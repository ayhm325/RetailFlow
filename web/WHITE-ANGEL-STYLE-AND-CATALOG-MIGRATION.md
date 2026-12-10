> Historical implementation note. The later catalog import supersedes the earlier empty/limited product-seed state; current seed contents and limitations are documented in `tools/NexaCoreCatalogSeeder/README.md` and `doc/05-data/WhiteAngel-Storefront-Catalog.md`.

# Storefront visual and catalog migration

## Implemented in this package

- Applied the previous White Angel-inspired layout correction to the full RetailFlow repository: compact storefront header, horizontal category rail, three-column mega-menu, search, and wide storefront hero.
- Replaced the NexaCore tenant's dark storefront palette with a light white/blue retail palette, scoped to that storefront only. Merchant and platform workspaces retain their existing theme.
- Updated the backend catalog seeder with the 22-category computer/electronics taxonomy observed in the reference navigation: Gaming PCs, Graphics Cards, Processors, Motherboards, Monitors, Memory, Storage, CPU Coolers, Power Supplies, PC Cases, Accessories, Networking, Power Strips, Others, Samsung Gift, Laptops, White Friday, Phone & Tablet Accessories, Phones & Tablets, Keyboards, Mice, and Headphones.
- At this earlier checkpoint, the demo products were limited to Laptops, Monitors, Keyboards, Mice, and Headphones. The current 356-product seed is a later update documented in the current catalog runbook.
- The storefront category and mega-menu surfaces continue to read categories from the public catalog API; the seeder is the source of the initial taxonomy.
- The hero now uses original generated computer-workstation artwork and displays the configured store name instead of a hard-coded NexaCore wordmark.

## Backend behavior and safety

`tools/NexaCoreCatalogSeeder` creates missing categories idempotently through the existing merchant catalog service. It does not rename or delete existing categories, delete products, or publish products. Existing product SKUs are reused. Newly created products remain Draft. No database migration is required because category persistence and the public category API already exist.

Run the seeder only after the store is Active and configured for JOD, following the tool's existing configuration instructions. Review the seed file before applying it to a non-development database.

## Asset and brand boundary

This implementation does not copy White Angel's logo, proprietary product photography, campaign artwork, brand marks, website copy, source code, or other protected commercial assets. It follows broad, publicly observable ecommerce layout patterns and uses original artwork and generic category terminology. Add product photos and brand logos only when you own them or have appropriate licenses. The existing store slug is retained to avoid breaking tenant routes and data ownership.

## Verification boundary

The category seed JSON and package JSON were parsed successfully; category slugs are unique and every demo product references an included category. Node available in this environment is v22.16.0 while the frontend declares Node `^22.22.2 || ^24.15.0 || >=26.0.0`; `node_modules` is absent and the .NET SDK is unavailable. Therefore frontend build, lint, tests, backend build, and integration tests were not run. No successful build or database execution is claimed.
