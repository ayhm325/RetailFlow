# NexaCore Backend Contract Requirements

This document records the frontend data contract assumed by the expanded storefront. It is intentionally explicit because the front end has been designed ahead of some backend capabilities. The frontend API client is the source of truth for exact path names and query-string keys; this document describes the required payload fields and behavior.

## 1. Store identity and delivery

### Existing client calls

- `GET /api/stores/{storeSlug}` → `PublicStoreIdentityDto`
- `GET /api/stores/{storeSlug}/delivery-zones` → `{ storeName, storeSlug, currencyCode, deliveryEnabled, zones: PublicDeliveryZoneDto[] }`

`PublicStoreIdentityDto` is expected to expose `storeName`, `storeSlug`, `storeType`, `currencyCode`, `logoUrl`, `primaryColor`, `contactEmail`, `contactPhone`, `deliveryEnabled`, `pickupEnabled`, and `publicAddress`.

## 2. Categories

### Client call

- `GET /api/stores/{storeSlug}/catalog/categories` → `{ storeName, storeSlug, categories: CatalogCategoryDto[] }`

Each category should provide:

- `id: string`
- `name: string`
- `slug: string` (canonical, stable route key)
- `sortOrder: number`
- `description?: string | null`
- `imageUrl?: string | null`
- `productCount?: number`

`productCount` is the complete category count, not the number returned in the current product page.

## 3. Brand directory

### Client call

- `GET /api/stores/{storeSlug}/catalog/brands` → `StoreBrandDto[]`

Each item:

- `id: string`
- `name: string`
- `slug: string` (canonical route key; should be unique within a store)
- `logoUrl?: string | null`
- `description?: string | null`
- `productCount?: number`

Brand slugs must be supplied by the server. Do not depend on deriving a slug from localized display names.

## 4. Product search and archives

### Client call

- `GET /api/stores/{storeSlug}/catalog/products`

Query parameters currently sent by the frontend:

- `page`, `pageSize`
- `search`
- `categorySlug`
- `brandSlug`
- `sort`: `newest | popular | discount | price_asc | price_desc | name_asc | name_desc`
- `minPrice`, `maxPrice`
- `inStock`
- Repeated parameters: `manufacturer`, `cpuBrand`, `gpuBrand`, `ramCapacity`, `ramType`, `ssdCapacity`
- `onSale`, `featuredOnly`

Response shape:

```json
{
  "page": 1,
  "pageSize": 16,
  "totalCount": 0,
  "totalPages": 0,
  "items": []
}
```

Each `CatalogProductSummaryDto` item must include existing base fields:

- `id`, `categoryId`, `categoryName`, `categorySlug`, `name`
- `price`, `currencyCode`, `primaryImageUrl`, `isAvailable`
- `brandName`, `brandSlug`, `regularPrice`, `discountPercent`, `createdAtUtc`, `shortDescription`, `isFeatured`

Enriched fields:

- `brandName?: string | null`
- `brandSlug?: string | null`
- `regularPrice?: number | null`
- `discountPercent?: number | null`
- `createdAtUtc?: string | null`
- `shortDescription?: string | null`
- `specifications?: Record<string, string | number | boolean | null> | null`

The server must apply filtering, sorting and pagination to the complete catalog before returning the page. `totalCount` and `totalPages` must refer to the filtered result, not just the returned `items`.

## 5. Filter facets

### Client call

- `GET /api/stores/{storeSlug}/catalog/filters`
- Optional query: `categorySlug`

Required shape:

```json
{
  "priceRange": { "min": 0, "max": 0 },
  "inStockCount": 0,
  "outOfStockCount": 0,
  "manufacturers": [{ "value": "", "label": "", "count": 0 }],
  "cpuBrands": [{ "value": "", "label": "", "count": 0 }],
  "gpuBrands": [{ "value": "", "label": "", "count": 0 }],
  "ramCapacities": [{ "value": "", "label": "", "count": 0 }],
  "ramTypes": [{ "value": "", "label": "", "count": 0 }],
  "ssdCapacities": [{ "value": "", "label": "", "count": 0 }]
}
```

Counts should be calculated within the store and active category scope. Facets must be based on normalized product specifications so values are consistent (`16 GB` must not split into unrelated variants like `16GB` and `16 gb`). The frontend can then render meaningful CPU/GPU/RAM/SSD filter groups without guessing from the visible page.

## 6. Product details

### Client call

- `GET /api/stores/{storeSlug}/catalog/products/{productId}` → `CatalogProductDetailsDto`

Base fields:

- `id`, `categoryId`, `categoryName`, `categorySlug`, `name`
- `description`, `sku`, `price`, `currencyCode`, `isAvailable`
- `images: [{ imageUrl, altText, sortOrder }]`

Enriched fields:

- `brandName?: string | null`, `brandSlug?: string | null`
- `regularPrice?: number | null`, `discountPercent?: number | null`
- `rating?: number | null`, `reviewCount?: number`
- `warranty?: string | null`
- `features?: string[]`
- `specificationGroups?: [{ title, items: [{ label, value }] }]`

Images should be sorted predictably by `sortOrder`, use stable URLs, and include product-level alternative text where possible. Specification groups should have stable titles and labels for consistent product comparison.

## 7. Cart and checkout

Existing frontend calls:

- `GET /api/stores/{storeSlug}/cart`
- `PUT /api/stores/{storeSlug}/cart/items` with `{ productId, quantity }`, optimistic version sent through `If-Match` when available
- `DELETE /api/stores/{storeSlug}/cart/items/{productId}`
- `DELETE /api/stores/{storeSlug}/cart`
- `POST /api/stores/{storeSlug}/checkout` with `{ fulfillmentMode, deliveryZoneId, deliveryAddress }` and `Idempotency-Key`

Cart response must remain:

- `storeId`, `customerId`, `currencyCode`, `subtotal`, `items`, optional `version`
- each item: `productId`, `productName`, `sku`, `unitPrice`, `quantity`, `lineTotal`, `isAvailable`

Guest cart is intentionally client-local. After authentication the frontend synchronizes guest items into the existing customer cart endpoint and then clears local guest storage. The server remains authoritative for inventory, current prices, eligibility, shipping charges and final order totals. Checkout must recalculate all such values; do not trust browser-submitted totals.

## 8. Order tracking

### Client call

- `POST /api/stores/{storeSlug}/orders/track`
- Body: `{ "orderNumber": "...", "phone": "..." }`
- Response: `OrderDto`

The endpoint must verify both order number and the phone number associated with that order. Use a generic failure response to avoid revealing whether an order number or phone is registered. Apply rate limiting and avoid logging raw phone numbers or other personal data. Return only customer-safe order status/timeline details.

## 9. Wishlist and comparison

Current implementation persists wishlist and comparison data locally per store. No API is required for the current user experience. If account-level cross-device synchronization is wanted later, expose authenticated customer endpoints for reading/upserting/removing saved product IDs. Comparison is limited to four products on the client for the current UI.

## 10. Operational and quality requirements

- Return consistent error payloads compatible with the existing `ApiError` / problem-details handler.
- Enforce store scoping on every catalog, brand, cart, checkout and tracking request.
- Validate pagination bounds and all filter values server-side.
- Use decimal-safe currency values and return the currency code with each monetary response.
- Avoid deriving rating or discount values when no source data exists.
- Add contract/integration tests for every new enriched field, filter combination, category count, stock count, brand route, and tracking privacy behavior.

## 11. Store-owner content still required

The About, Returns, Privacy and Terms pages currently contain bilingual structural draft copy. They are not legal approval. Replace with business-specific and legally reviewed content. Confirm contact channels, support hours, warranty wording, delivery fees, service areas, and return conditions before enabling production claims.


## 8. Implemented server contract and persistence

The current full-stack catalog implementation adds the following store-scoped entities and contracts:

- `Category.ParentCategoryId`, `Description`, and `ImageUrl`; public category responses are a flattened hierarchy with parent IDs and product counts aggregated across descendants.
- `Brand` with a unique `(StoreId, Slug)`, active state, logo URL, description, display order, and SQL Server `rowversion`.
- `Product.BrandId`, `CompareAtPrice`, `IsFeatured`, and `Warranty`.
- `ProductSpecification` with group/name/value/order and a unique product/group/name key. Specifications are returned as grouped values in product details and used by filter facets.
- Public routes: `GET /catalog/brands`, `GET /catalog/filters`, and extended `GET /catalog/products` filters.
- Merchant routes: `GET/POST /merchant/brands`, `PUT /merchant/brands/{brandId}`, hierarchical category CRUD, and product create/update extended with brand/pricing/specification fields.

All brand/category/product associations are checked against the current store. Category parent links use a composite store-scoped foreign key. Product specifications use a composite `(StoreId, ProductId)` foreign key. Brand and product/category updates use existing `If-Match`/rowversion conventions. Product specification replacement executes in a database transaction and advances the product rowversion.

Migration: `20261209220000_AddStorefrontCatalogCapabilities`. Review it in a disposable SQL Server database before deployment.

## 9. Specification input conventions

For CPU facets, use a group named `Processor` or `CPU`, or properties `CPU Brand` / `Processor Brand`. For GPU facets, use `Graphics` / `GPU`, or properties `GPU Brand` / `Graphics Card Brand`. For RAM facets, use a `Memory` / `RAM` group with `Capacity` / `Size` and `Type` / `Generation`. For SSD facets, use a `Storage` / `SSD` group with `Capacity` / `Size`. Keep values consistent across products (for example, always `32 GB`, not a mix of `32GB` and `32 GB`) so facet counts remain meaningful.
