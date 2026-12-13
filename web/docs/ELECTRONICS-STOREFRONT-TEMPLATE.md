# Electronics Storefront Template — RetailFlow

## Decision

The default storefront template for all newly created RetailFlow tenants is an electronics and PC-hardware store. The tenant's name, logo, currency, contacts and delivery configuration remain tenant-owned data. The template is applied in `PlatformStoreService.CreateStoreAsync` and can be initialized for an existing tenant from the merchant catalog workspace.

## Public storefront information architecture

- Homepage: hero carousel, Explore our categories, Best offers, Shop by Brand, New arrivals.
- Navigation: home, categories, deals, new arrivals, brands, shop all, order tracking and all-categories mega menu.
- Catalog journeys: all products, category/product filters, brand pages, offers and new arrivals.
- Product journeys: details, grouped technical specifications, warranty, sale price, wishlist and compare.
- Checkout journeys: cart, checkout, customer account, orders and public order tracking.
- Information journeys: about, returns, privacy and terms. Merchants must replace generic policy content with approved store-specific terms before launch.

## Seeded catalog taxonomy

The per-store seed currently creates these main departments and subcategories (bilingual name fields are stored on the category entity):

- Gaming PCs IN JORDAN
- Graphics Card
- MONITOR
- CPU
- Motherboard → INTEL MOTHERBOARD IN JORDAN
- Memory - RAM
- SSD
- CPU Cooler
- Power Supply
- GAMING CASE
- Accessories → MICE, Gaming Keyboards, Gaming Headset IN JORDAN, MICS
- NETWORK
- Power Strip
- Mobile Phones Jordan
- Others

The default manufacturer directory is tenant-scoped and idempotently inserted. Merchants may add or update their own manufacturers from the Brands workspace. Brand logos remain merchant-provided assets.

## Domain and persistence

- `Category.ParentCategoryId` provides a self-referencing hierarchy. Composite foreign keys include `StoreId` to prevent cross-tenant parent references.
- `Brand` stores a tenant-owned manufacturer with a unique `(StoreId, Slug)` key.
- `Product.BrandId` is an optional tenant-scoped reference to `Brand`.
- `Product.RegularPrice` stores the prior/list price; a database check constraint prevents it being lower than `Product.Price`.
- `Product.Warranty` stores merchant-authored warranty text.
- `ProductSpecification` stores structured product attributes with normalized keys/values for hardware facet filtering.

Migration: `20261209200000_AddElectronicsCatalogTemplate`.

## API surface

Public catalog:

- `GET /catalog/categories` — active tenant departments and product counts.
- `GET /catalog/brands` — active tenant brands and published-product counts.
- `GET /catalog/filters` — category-aware price, stock, manufacturer and hardware facets.
- `GET /catalog/products` — category-descendant filtering, brand, min/max price, stock, sale, manufacturer and technical-spec filters; sort values `newest`, `popular`, `discount`, `price_asc`, `price_desc`, `name_asc`, `name_desc`.
- `GET /catalog/products/{id}` — product images, brand, current/list price, warranty and grouped specifications.

Merchant catalog:

- `POST /merchant/catalog/initialize-electronics-template` — idempotently adds missing default categories and brands for an existing tenant.
- `GET/POST /merchant/brands`, `PUT /merchant/brands/{id}` — tenant-scoped brand management.
- Existing category CRUD accepts parent category, Arabic name, description, image and icon metadata.
- Existing product CRUD accepts brand, regular price, warranty and up to 100 structured specifications.

## Data policy

The new-tenant seed adds the template; it does not manufacture product inventory, product images, stock, discounts, reviews or warranty promises. Existing experimental rows are not automatically deleted because product, cart, order and audit relationships must not be destroyed implicitly. For a development database that is intentionally disposable, reset it through the project's controlled development database process before loading real product data. Apply the EF Core migration before deploying these changes.

## Copyright and merchant content

White Angel's public category labels and manufacturer names are factual catalog references. RetailFlow does not bundle its proprietary logo, brand artwork, campaign banners, original product photography, copied marketing descriptions or customer content. Use product images and other assets that the store owner is licensed to use.

## Verification boundary

The source tree and migration were edited in this delivery. A production build and EF migration execution must still be performed in an environment with the repository's supported Node/.NET SDK versions and configured SQL Server. Do not mark deployment-ready solely from static source inspection.
