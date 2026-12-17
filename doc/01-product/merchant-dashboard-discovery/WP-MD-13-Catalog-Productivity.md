# WP-MD-13 — Catalog Productivity Implementation Record

- **Work Package:** `WP-MD-13` (`P1`, Dependencies: `WP-MD-00`, `DEC-013`)
- **Date:** `2026-12-16`
- **Decision Governance:** `DEC-013` remains `PENDING OWNER APPROVAL`. Direct binary image upload persistence (`CAT-010`) remains blocked until owner approval of storage provider, limits, and decode/cleanup policy.

## 1. Implemented Capabilities (`CAT-011` & `CAT-012`)
- **Bulk Catalog State Operations (`POST /api/stores/{slug}/merchant/products/bulk-state`):**
  - Supports `Publish`, `Draft`, and `Archive` for `1..50` products per request.
  - Reuses `IMerchantCatalogService.PublishProductAsync`, `MoveProductToDraftAsync`, and `ArchiveProductAsync` with per-item `ExpectedVersion` (`If-Match` / `RowVersion`) and isolated `ChangeTracker` recovery so partial success returns exact per-item outcomes (`Succeeded`, `Conflict412`, `InvalidTransition`, `NotFound`).
- **Safe Filtered Product CSV Export (`POST /api/stores/{slug}/merchant/products/export`):**
  - Reuses `MerchantProductFilter` server-side (bounded to `1000` rows), applies `CsvExportSanitizer` (`SanitizeCell` + `FormatNumericCell` + UTF-8 BOM), and writes security audit logs.
- **Frontend (`MerchantProductsSection.tsx`):**
  - Per-product and select-all checkboxes (desktop table & mobile cards), inline bulk action bar (`Bulk Publish`, `Bulk Draft`, `Bulk Archive`, `Clear`), partial-success feedback banner, and `Export CSV` action.

## 2. Provider-Neutral Media Storage Design (`CAT-010` — Blocked on `DEC-013`)
- Proposed `IProductMediaStorageProvider` abstraction (Azure Blob / S3-compatible), randomized store-scoped object keys (`stores/{storeId}/products/{productId}/{guid}`), max file size (`<= 5 MB`), magic-byte + image decode re-encoding (stripping EXIF/scripts, never trusting browser MIME headers alone), and outbox-backed orphan cleanup on product/image deletion.
