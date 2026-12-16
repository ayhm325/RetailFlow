# WP-MD-02 — Orders & Products Filter Parity and URL Synchronization

- **Branch:** `feature/wp-qa-01g-and-storefront-updates`
- **HEAD Commit SHA:** `7bc42b3a96a8f4eaaf09a30e72cbd179cb35a20d`
- **Implementation Date:** `2026-12-15`
- **Verdict:** **`PARTIALLY VERIFIED`** *(Backend SQL integration, Domain unit tests, Vitest, TypeScript, ESLint, and Vite build all passed; live authenticated Playwright E2E remains `BLOCKED` by environment)*

---

## 1. Original Findings & Root Cause
1. **Orders Date Range (`fromUtc` / `toUtc`):** `MerchantEndpoints.cs` (`GET /orders`, `POST /orders/search`) and `OrderService.GetMerchantOrdersAsync` already supported `FromUtc` (inclusive `>=`) and `ToUtc` (exclusive `<`), and `merchant.api.ts` already defined `fromUtc` / `toUtc`, but `MerchantOrdersSection.tsx` had no date inputs.
2. **Pending Inventory Disposition (`hasPendingDisposition`):** `MerchantOverviewService.cs` previously routed mixed `Failed` + `Cancelled` pending dispositions to unfiltered `/orders` because `MerchantOrderFilter` lacked `hasPendingDisposition`.
3. **Products Filters (`brandId` / `hasReservations`):** `MerchantEndpoints.cs` (`GET /products`), `MerchantCatalogService.GetProductsAsync`, and `merchant.api.ts` already supported `brandId` and `hasReservations` (`true` / `false` / omitted), but `MerchantProductsSection.tsx` did not expose either control.
4. **URL Synchronization:** Both `MerchantOrdersSection.tsx` and `MerchantProductsSection.tsx` only read `window.location.search` on initial mount; changing filters or pages did not update the URL, and browser Back/Forward (`popstate`) was not handled.

---

## 2. Filter Contract & URL Serialization Rules

- **Shared Helper:** `web/src/features/merchant/components/merchant-filters.ts`
- **Orders URL Parameters:** `q`, `orderStatus`, `fulfillmentStatus`, `fulfillmentMode`, `paymentStatus`, `hasPendingDisposition` (`true` | `false`), `fromDate` (`YYYY-MM-DD`), `toDate` (`YYYY-MM-DD`), `page` (`>= 2`).
- **Products URL Parameters:** `q`, `status`, `availabilityStatus`, `categoryId` (UUID), `brandId` (UUID), `hasReservations` (`true` | `false`), `page` (`>= 2`).
- **Canonical Rules:** Default values (`'all'`, `''`, `page === 1`) are omitted from URLs; explicit `'false'` values for `hasReservations` and `hasPendingDisposition` are preserved; malformed enums, non-UUID IDs, invalid dates, and `page < 1` are normalized safely on parse without crashing.
- **History & Loop Prevention:** UI changes push history via `window.history.pushState` only when `nextSearch !== window.location.search`; `popstate` listeners re-parse `window.location.search` without calling `pushState`.

---

## 3. Date & Timezone Semantics
- Store-local dates (`fromDate`, `toDate` in `YYYY-MM-DD`) are converted to UTC using the store's authoritative `TimeZoneId` (fetched lazily from `GET /api/stores/{slug}/merchant/settings` when date filters are active, defaulting to `'UTC'`).
- `fromUtc` is the UTC instant of `00:00:00` on `fromDate` in `TimeZoneId` (inclusive `CreatedAtUtc >= fromUtc`).
- `toUtc` is the UTC instant of `00:00:00` on `toDate + 1 day` in `TimeZoneId` (exclusive `CreatedAtUtc < toUtc`), matching `OrderService.GetMerchantOrdersAsync`.
- Invalid ranges (`fromDate > toDate`) display an inline `role="alert"` validation message and suppress invalid API calls.

---

## 4. Backend & Frontend Changes
- **Backend:**
  - `src/RetailFlow.Application/Orders/OrderContracts.cs`: Added `bool? HasPendingDisposition = null` to `MerchantOrderFilter`.
  - `src/RetailFlow.Infrastructure/Orders/OrderService.cs`: Added SQL predicate for `HasPendingDisposition` (`true`/`false`) matching `FulfillmentAttemptStatus.Failed | Cancelled` with `ReturnDisposition.Pending`.
  - `src/RetailFlow.Api/Merchant/MerchantEndpoints.cs`: Wired `hasPendingDisposition` on `GET /orders` and `POST /orders/search`.
  - `src/RetailFlow.Infrastructure/Stores/MerchantOverviewService.cs`: Updated `PendingInventoryDisposition` `TargetRoute` to `"orders?hasPendingDisposition=true"`.
- **Frontend:**
  - `web/src/api/endpoints/merchant.api.ts`: Added `hasPendingDisposition` to `MerchantOrdersFilterParams`, `getOrders`, and `searchOrders`.
  - `web/src/features/merchant/components/merchant-filters.ts`: Pure URL parsing, validation, canonical serialization, and store-timezone UTC conversion.
  - `web/src/features/merchant/components/MerchantOrdersSection.tsx`: Exposed `fromDate`, `toDate`, `hasPendingDisposition`, range validation, and full URL + `popstate` sync.
  - `web/src/features/merchant/components/MerchantProductsSection.tsx`: Exposed `brandId` (with safe unknown-brand fallback) and `hasReservations` (`all` / `true` / `false`), plus full URL + `popstate` sync.

---

## 5. Verification & Remaining Risks
- **Backend SQL Server (`MSSQLLocalDB`):** `MerchantFiltersSqlIntegrationTests` + `MerchantOverview` (`11/11` passed), `RetailFlow.Domain.UnitTests` (`71/71` passed).
- **Frontend:** `tsc -b` passed, `eslint .` passed, `vitest run --run src/features/merchant` passed (`52/52` across 11 files, including `merchant-filters.test.tsx`), `vite build` passed (`1.75s`), `git diff --check` passed.
- **Remaining Blockers / Deferred Work:**
  - Live authenticated **Playwright E2E** remains `BLOCKED` (env vars unset / no running Product Host); `InventoryAdjustmentTests.Test4` Production-host TLS remains `BLOCKED` on LocalDB.
  - Sorting (`sortBy` / `sortDirection`) is not supported by existing backend `Orders` / `Products` endpoints and remains deferred.
