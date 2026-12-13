# Product Catalog Seed Dataset

Generated: 2026-12-09

## Files
- `products.json` — complete dataset with nested tags, specifications and image arrays.
- `products.csv` — flat import version; nested fields are JSON strings.
- `products-observed.json` — only records transcribed from visible public product listings.
- `products-demo.json` — fictional records generated to broaden test coverage.
- `categories.json` — category lookup list and counts.
- `brands.json` — brand lookup list and counts.
- `dataset-info.json` — data-origin and quality notes.

## Dataset composition
- Observed public listing records: 245
- Generated demo records: 111
- Total: 356

## Import guidance
1. Import categories and brands first, mapping their `id` / `name` to your own foreign keys.
2. Import products, mapping `category` and `brand` to your database model.
3. Treat `stock_quantity = null` as unknown, not zero.
4. Retain `data_origin` and `is_demo` so generated rows can be filtered or deleted safely.
5. `images` is intentionally empty and `primary_image_url` is null. Populate with your own local assets or verified image URLs.
6. Prices are numeric JOD values; `compare_at_price` is the previous/list price where visible. `discount_percentage` is calculated when both prices exist.

## Accuracy and provenance
- Observed products are factual listing-card metadata (names, displayed current prices, previous prices and stock labels) transcribed from selected pages of `https://whiteangeljo.com/shop/` on 2026-12-09. This is **not a complete export** of the source website.
- The store's visible product count changed during inspection (different crawls displayed 488 and 606 products). The 245 observed rows in this package are only the product cards we could extract from selected pages, not all the store's products.
- Descriptions are generated category-aware summaries, not copied product descriptions. For most observed products, detailed technical attributes were inferred only from the visible product title. Only the GravaStar Mercury M2 record has specifications verified from an opened product-detail page.
- Product image URLs were not extracted; there are no product image files in this archive.
- Observed stock labels and prices are point-in-time snapshots and can change without notice. `stock_quantity` is null for observed listings because the site did not expose exact quantities.
- Demo records are fictional examples with synthetic prices and generated stock quantities, marked with `is_demo=true` and `data_origin=generated_demo`.
- Do not use this dataset as a live price feed, merchant inventory, or proof of availability.
