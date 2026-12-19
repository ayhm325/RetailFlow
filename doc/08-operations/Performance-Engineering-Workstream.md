# RetailFlow — Performance Engineering Workstream

**Date:** 2026-12-18  
**Status:** PERF-01–PERF-12 are integrated in `main`; PERF-13 category-ancestry optimization is implemented on `perf/category-hierarchy-resolution`. `GAP-018` remains open pending representative load tests and Query Store evidence.  
**Baseline inspected:** `main` at `d036ec79330b0a07cbc280cc43d12e107d1caba0`  
**Implementation branch:** `feature/performance-category-hierarchy` (PERF-13)

## 1. Engineering policy

Performance changes must be evidence-led. A correlated SQL subquery is not automatically an N+1 problem; it can still be one database command. Conversely, awaited queries inside per-item loops are likely N+1 patterns and must be measured at the database-command boundary.

For each finding:

1. Identify the source path and the input-size-dependent work.
2. Count database commands and inspect generated SQL.
3. Preserve tenant predicates, domain invariants, business definitions, concurrency tokens, transaction boundaries, idempotency, and audit records.
4. Add regression coverage for both query growth and business correctness.
5. Use SQL Server Query Store and actual execution plans before adding/changing indexes or claiming a latency improvement.

Do not infer a latency percentage from fewer SQL commands. Query count, logical reads, CPU, allocations, and end-to-end P95/P99 are separate measurements.

## 2. PERF-01 — Customer return inspection restock N+1

**Finding:** Confirmed in the pre-change source.

**Source:** `src/RetailFlow.Infrastructure/Returns/CustomerReturnService.cs`, `ApplyInspectionAndRestockAsync`.

For each return line marked `Restockable`, the old implementation awaited an `InventoryItems` lookup and, when a row existed, a separate active stock-count lock query. With N matching return lines, these per-line reads grew linearly (two reads per matching line).

**Implementation on this branch:**

- Collect all restockable lines.
- Load the required inventory rows in one store-scoped query, using distinct product/variant targets.
- Call the batch overload of `InventoryCountLockGuard` once.
- Resolve exact `(ProductId, VariantId)` keys in memory with a dictionary/HashSet.
- Keep the domain `AdjustOnHand` operation, one traceable `InventoryAdjustment` per line, the existing transaction, lock lease predicate, and final save.

**Regression:** `Returns_Inspection_Batches_Inventory_And_Lock_Reads_For_Multiple_Restockable_Lines` instruments EF Core SQL commands for three lines. A red run against the old implementation failed with **Expected 1 / Actual 3** inventory reads; the fixed implementation passed the same test. The full PERF-01 CI run passed.

- PERF-01 full CI: https://github.com/ayhm325/RetailFlow/actions/runs/50157074584

## 3. PERF-02 — Merchant notification outbox recipient N+1

**Finding:** Confirmed in the pre-change source.

**Source:** `src/RetailFlow.Infrastructure/Notifications/MerchantNotificationOutboxProcessor.cs`, `ProcessClaimedEventAsync`.

The worker first loaded active MerchantOwner recipients. The old implementation then queried inbox existence and saved once per recipient.

**Implementation on this branch:**

- Load existing recipient IDs for the event/store/deduplication key in one query, constrained to the already-resolved active recipients so SQL Server can use the existing unique index key order (`StoreId`, `RecipientUserId`, `DeduplicationKey`). The race-recovery re-read is similarly constrained to pending recipients.
- Build missing notifications in memory.
- Use `AddRange` and one `SaveChangesAsync` on the normal path.
- Preserve the unique database constraint as the idempotency boundary.
- On a concurrent replay/unique-key race, re-read once and use the per-recipient guard only for the remaining race cases.

**Regression:** `Sql_Outbox_Batches_Inbox_Deduplication_Reads_For_Multiple_Recipients` seeds four recipients, asserts one normal-path SELECT from `MerchantNotifications`, and verifies all rows and the completed outbox state.

**Validation:** PERF-02 full CI passed, including Release build, Frontend Quality, Redis, all three SQL integration shards, and all three Playwright shards.

- PERF-02 full CI: https://github.com/ayhm325/RetailFlow/actions/runs/50158652263

## 4. PERF-03 — Merchant Overview inventory and Action Center materialization

**Findings:** Confirmed full-store product and queue collections were materialized when the UI needed aggregate counters or only the oldest matching item.

**Sources:**
- `src/RetailFlow.Infrastructure/Stores/MerchantOverviewService.cs`
- `MerchantOverviewService.BuildActionCenterAsync`

**Implementation:**

- Store settings, currency precision, store type, category/brand counts, and delivery-zone counts are now projected together in the store-context query.
- Inventory aggregates are grouped in SQL by the real product-status key; the application receives at most one row per status instead of one row per product.
- Pending disposition and delayed fulfillment queues use SQL counts plus one oldest-item query rather than materializing every matching attempt/order.
- COD action-center counts and amount reuse the authoritative COD snapshot; only the oldest COD order is fetched for the queue item.
- Existing tenant filters, product variant rules, archived-product treatment, 24/48-hour thresholds, and COD metric definitions are preserved.

**Regression:** `Overview_Aggregates_Inventory_In_SQL_And_Preserves_Status_And_LowStock_Semantics` creates 33 products across Published/Draft/Archived and stock states, checks the exact dashboard totals, and asserts one Product SELECT for the inventory aggregate.

## 5. PERF-04 — Merchant Inventory Report aggregation and bounded attention list

**Finding:** The report loaded an inventory projection for every product, computed all summary counters in application memory, then sorted low-stock rows and returned only 25.

**Source:** `src/RetailFlow.Infrastructure/Stores/MerchantReportsService.cs`, `GetInventoryReportAsync`.

**Implementation:**

- Aggregate totals and counts in SQL grouped by `ProductStatus`; the application receives no more than the status-group rows.
- Preserve the existing simple-product versus variant-managed inventory calculations.
- Apply the existing available-stock clamp and archived-product exclusions.
- Fetch attention products with SQL ordering and `Take(25)`, not a full product-row materialization.

**Regression:** `InventoryReport_Aggregates_AllProducts_In_SQL_And_Limits_AttentionRows_To25` asserts the exact snapshot totals for 33 products, the 25-item attention cap and ordering, and exactly two Product SELECT commands (aggregate + bounded attention list).

## 6. PERF-05 — Store-local sales aggregation in SQL

**Finding:** Sales report and overview code previously materialized one row per qualifying order, then converted UTC timestamps to the store timezone and accumulated totals/series in application memory.

**Sources:**
- `MerchantReportsService.GetSalesReportAsync`
- `MerchantOverviewService.GetOverviewSummaryAsync`

**Implementation:**

- Use the EF Core SQL Server `EF.Functions.AtTimeZone` mapping to derive the store-local calendar date in SQL.
- Group by local date and aggregate product sales, unit counts, and order counts in SQL.
- Return at most one row per calendar day for the requested current/previous window instead of one row per order.
- Convert IANA timezone IDs to Windows timezone IDs for SQL Server; preserve UTC range boundaries for query filtering.
- Keep the existing sales definition (confirmed/completed product sales, excluding delivery fees), AOV calculation, comparison windows, and chart bucketing.

**Regression:** `SalesAnalytics_Aggregates_By_StoreLocalDate_Across_UtcMidnight` seeds orders on either side of UTC midnight for an `Asia/Amman` store. It asserts that the 21:30 UTC order belongs to the next local date and the 20:30 UTC order stays on the prior date in both Merchant Overview and Sales Reports.

## 7. PERF-06 — Bulk product state reads

**Finding:** `BulkUpdateProductStateAsync` previously delegated each item to a separate state-change method that loaded the product again.

**Source:** `src/RetailFlow.Infrastructure/Catalog/MerchantCatalogService.cs`.

**Implementation:**

- Load distinct product IDs once with a `StoreId` predicate.
- Apply the same domain Publish/Draft/Archive methods and caller-supplied If-Match check.
- Save each item separately so the endpoint retains partial-success and per-item RowVersion semantics.
- Preserve NotFound, Conflict412, and InvalidTransition outcomes.
- Reload only the individual tracked entity when a write loses a concurrency race.

**Regression:** The SQL integration test extends the existing bulk-state partial-success scenario with a duplicate product using the original version. It asserts one Product SELECT for the batch, one success, and conflicts for the repeated/stale items, while keeping cross-store IDs NotFound.

## 8. PERF-07 — Public catalog filter facet aggregate queries

**Finding:** `GetFilterFacetsAsync` used separate Min, Max, InStock, and Total commands. These were a fixed query count, not N+1.

**Source:** `src/RetailFlow.Infrastructure/Catalog/PublicCatalogQueryService.cs`.

**Implementation:**

- Combine simple-product prices and active variant prices, then compute Min/Max in one grouped SQL query keyed by StoreId.
- Compute Total/InStock counts in one grouped SQL query keyed by StoreId.
- Preserve the current variant-effective-price rules, active-variant filter, simple-product inventory predicate, store visibility, and category filter.
- Keep manufacturer and five specification facets in their existing bounded queries; do not combine them by materializing an unbounded value set or changing their top-40 semantics.

**Regression:** `CatalogFilterFacets_CombinesPriceAndStockAggregates_IntoTwoReads` asserts Min/Max/InStock/OutOfStock semantics and instruments the Product read commands (two aggregate commands plus the existing manufacturer/specification facet commands).

## 9. PERF-08 — Stock count reconciliation N+1

**Finding:** Confirmed in the pre-change source.

**Source:** `src/RetailFlow.Infrastructure/Inventory/StockCountService.cs`, `ApplyReconciliationAsync`.

Each approved line previously awaited its own store-scoped `InventoryItems` lookup while the reconciliation transaction was active.

**Implementation:**

- Collect approved lines first.
- Query all affected inventory targets in one store-scoped batch, separated by simple product IDs and variant IDs.
- Resolve each line through the composite `(ProductId, VariantId)` dictionary.
- Preserve decision order, missing-inventory behavior, observed-count baseline, variance validation, reserved-quantity guard, `AdjustOnHand`, and one ledger adjustment per non-zero variance.
- Keep the existing transaction and final `SaveChangesAsync`.

**Regression:** `StockCount_Reconciliation_Batches_InventoryReads_ForMultipleApprovedLines` creates and physically submits three count lines, then uses an EF Core command interceptor during reconciliation and asserts one reader SELECT from `InventoryItems`, plus all three final balances and three traceable ledger adjustments.

## 10. PERF-09 — Public catalog random-sort pagination

**Finding:** The random-sort path loaded every matching product ID into application memory, shuffled that full list, selected the requested page, and issued another query to retrieve page summaries. The storefront sends a stable `Seed` for paginated random browsing, so replacing this with a per-request random function would break page consistency.

**Source:** `src/RetailFlow.Infrastructure/Catalog/PublicCatalogQueryService.cs`, `GetProductsAsync`.

**Implementation:**

- Map EF Core to SQL Server's built-in `CHECKSUM(ProductId, Seed)` using `HasDbFunction`.
- Sort by that seeded key in SQL and use `ProductId` as a deterministic tie-breaker because checksum collisions are possible.
- Apply `Skip/Take` and the existing summary projection in the same page query.
- Preserve `TotalCount`, page numbering, all filters, tenant scoping, and the client-supplied seed. When a seed is absent, generate one for that request as before.

This changes the normal random-sort path from transferring all matching IDs and then fetching summaries to a bounded page-result transfer. SQL Server still evaluates a sort over the matching rows; actual CPU/plan impact must be assessed on representative cardinalities.

**Regression:** `RandomCatalogSort_UsesSeededSqlPaging_AndIsStableAcrossPages` seeds 24 products, requests two pages and repeats page one with the same seed, asserts repeatability and no overlap between pages, and verifies one SQL `CHECKSUM` + `OFFSET` page command per request.

## 11. PERF-10 — Storefront WebGL atmosphere code splitting

**Finding:** `App.tsx` eagerly imported `StorefrontAtmosphere` through the storefront feature barrel even though the decorative WebGL canvas is rendered only on customer storefront routes. The component imports `WebThreads`, which contains the WebGL rendering implementation.

**Implementation:**

- Replace the eager import with a direct dynamic import of `StorefrontAtmosphere` via `React.lazy`.
- Place a local `Suspense fallback={null}` around the decorative layer; this keeps the header and route content independent of the WebGL chunk download.
- Preserve the one-background-per-storefront-route lifecycle and existing responsive/reduced-visibility behavior in `WebThreads`; no rendering parameters were changed.
- Add App integration coverage proving that the atmosphere appears on storefront routes and is absent on merchant dashboard routes.

The module is now requested only when the storefront atmosphere is rendered. The actual initial-bundle byte reduction must be taken from the final Vite build output; do not infer a size or latency percentage from the source change alone.

**Regression:** `App.test.tsx` verifies the atmosphere appears on storefront navigation and unmounts when navigating to the merchant workspace. `AppHeader.test.tsx` also verifies that the merchant Silk module is not rendered for a customer header and loads when a MerchantOwner header is rendered.

**Official guidance:** React documents `lazy` and `Suspense` as the supported way to defer component code until first render and display a fallback while it loads.

## 12. PERF-11 — Defer merchant-header Silk WebGL from the shared app entry

**Finding:** `AppHeader` is eagerly imported by the shared app shell, and it statically imported `Silk` even though the Silk canvas is only rendered in the `MerchantOwner` header branch. That made the WebGL implementation a dependency of the shared entry chunk.

**Implementation:**

- Replace the static `Silk` import with `React.lazy(() => import(...))`.
- Add a local `Suspense fallback={null}` around the decorative canvas while preserving the existing gradient overlay and all Silk parameters.
- Keep the existing merchant route and visual behavior unchanged; no user interaction or business logic depends on the canvas.

This defers the shared-header dependency until the merchant header is rendered. The actual bundle-byte effect is determined by Vite's production output and must be inspected there; no size or FCP percentage is claimed from code inspection alone.

**Official guidance:** React's `lazy` defers a component's module until first render and `Suspense` provides a local fallback while the module loads.

## 13. PERF-12 — Cart read avoids loading variant inventory twice

**Finding:** `CartService.GetCartAsync` loaded every `InventoryItem` row through `Product.InventoryItems`, then separately loaded the selected `ProductVariant` rows with their inventory. For variant-enabled products, the product-level inventory collection is not used to calculate availability; the selected variant's inventory is the authoritative source.

**Implementation:**

- Filter the product include to `InventoryItems.Where(i => i.VariantId == null)`.
- Keep the store-scoped `ProductVariants` query and each selected variant's `InventoryItem` navigation unchanged.
- Preserve simple-product availability, variant availability, line-price calculation, cart totals, and tenant predicates.

This bounds the product include to simple-product inventory rows instead of transferring all variant stock rows again. The SQL integration test captures the product/inventory command and asserts the `VariantId IS NULL` predicate while verifying that two variant lines and their expected subtotal remain correct.

**Regression:** `MerchantProductVariantsSqlIntegrationTests` runs `CartService.GetCartAsync` through a command interceptor on SQL Server and verifies both the filtered query and the cart DTO.

## 14. PERF-13 — Memoized public category ancestry resolution

**Finding:** `PublicCatalogQueryService.LoadVisibleCategoryNodesAsync` previously walked every active category's full parent chain independently. In a deep or heavily shared hierarchy, the same ancestors were re-visited for many descendants, giving expected work proportional to `N × depth` (and quadratic behavior for a long single-parent chain).

**Implementation on `perf/category-hierarchy-resolution`:**

- Introduce one store-scoped `CategoryHierarchyResolver` and use it for both public catalog category listing and customer saved-products visibility.
- Resolve each category's visibility once and memoize the result by category ID with an iterative path walk.
- Remove the saved-products service's separate hard-coded 32-level traversal limit; both read paths now apply the same active-ancestor, missing-parent, and cycle rules.
- Replace recursive public category subtree counting with an iterative post-order traversal, avoiding call-stack growth on deep trees.
- Keep the existing single store-scoped, no-tracking category projection query; no cache, schema change, or index was introduced.

Expected visibility resolution and subtree aggregation work are O(N) average time with hash-based lookups and O(N) auxiliary memory, instead of re-walking ancestor chains per category. This is an algorithmic complexity improvement, not a measured request-latency percentage.

**Regression:** `VisibleCategoryResolver_MemoizesAncestorChains_AndPreservesVisibilityRules` covers active deep chains (256 levels), inactive ancestors, missing parents, cycles, parity with the shared saved-products resolver, and iterative subtree totals.

**Verification:** The original PERF-13 branch run passed all 12 RetailFlow CI jobs and Security/Supply Chain before this follow-up. The shared resolver and iterative count changes require a fresh full CI run. No timing threshold is asserted because wall-clock thresholds are environment-dependent.

## 15. PERF-14 — Merchant notification inbox count aggregation

**Finding:** `MerchantNotificationInboxService.GetInboxAsync` issued two separate SQL `COUNT` queries (unread and filter-specific total) before fetching the bounded page.

**Implementation on `feature/performance-notification-inbox-counts`:**

- Compute unread and read totals together in one grouped SQL aggregate.
- Derive `TotalCount` from the requested filter without another database round-trip.
- Keep the page query separate and bounded by the existing page size, deterministic `CreatedAtUtc` + `Id` ordering, store ID, and recipient user ID.
- No schema/index/cache/API DTO changes.

This reduces the inbox read path from three SQL reader round-trips to two (one aggregate and one page query). The SQL integration regression asserts the two-command contract for all, unread-only, and read-only views, including the counts and returned items.

**Verification:** Pending RetailFlow CI and SQL Server integration on this branch. The query-count reduction is structurally asserted; no end-to-end latency percentage is claimed without representative load measurements.

## 16. Additional source-level candidates — not changed without workload evidence

These are not currently labelled as confirmed bottlenecks.

| Priority | Area | Observed shape | Next evidence required |
|---|---|---|---|
| P1 | `PublicCatalogQueryService.GetProductsAsync` — seeded random sort | Implemented in PERF-09: SQL `CHECKSUM(ProductId, Seed)` ordering with a unique tie-breaker and bounded `Skip/Take`. | Measure CPU, logical reads, sort spills, and execution plans at representative catalog sizes; query count alone is insufficient. |
| P2 | `PublicCatalogQueryService.GetFilterFacetsAsync` | Executes a fixed sequence of min/max/count/manufacturer/specification-facet queries; this is not per-row N+1. | Capture request query count, SQL plans, and facet cardinality. Combine only with bounded per-facet top-N results and equivalent semantics. |
| P2 | Merchant inventory movement projections | Uses correlated scalar subqueries in a single SQL command. | Inspect actual plan and logical reads; do not call this N+1 without evidence of multiple round trips. |
| P2 | `CustomerSavedProductService.LoadVisibleCategoryIdsAsync` | Materializes store category nodes and evaluates ancestry in memory. | Measure real category cardinality/depth and cycle frequency before considering recursive SQL or a safe hierarchy cache. |
| P2 | `StockCountService` | Reconciliation inventory targets are loaded in one store-scoped batch (PERF-08); response mapping retains one fixed store-wide count query. | Continue validating mixed simple/variant sessions and active-lease/concurrency regressions on SQL Server. |
| P2 | Notification outbox race recovery | Normal path is batched; rare concurrent unique-key races retain a per-recipient retry guard. | Measure race frequency and contention before making race handling more complex. |

## 16. Measurement and database tuning rules

- Use EF Core command interception/logging to observe command count and duration in controlled tests.
- Use SQL Server Query Store for frequent/resource-intensive query identification, plan history, runtime statistics, and wait categories.
- Inspect actual execution plans and existing indexes before introducing migrations.
- Do not add speculative or duplicate indexes. Indexes consume storage and impose write-maintenance cost.
- Compare representative small, medium, and large tenant datasets. A query-count improvement alone does not prove lower CPU, logical reads, memory allocations, or end-to-end latency.
- Keep public catalog caching and tenant-specific response caching behind explicit cache-key, invalidation, authorization, and data-isolation design; no speculative cache was introduced.
- The existing k6 script now rotates through public store identity, delivery zones, categories, brands, filters, paged products, and optionally a supplied published product ID while retaining two requests per iteration. k6 execution itself still requires a controlled staging/local environment.
- React application pages already use route-level `lazy()`/Suspense and request hooks already use `AbortController`; no duplicate lazy-loading or cancellation layer was added.

**Governance:** This workstream contributes to the repository's existing `GAP-018` Performance & Load validation gap in `doc/07-quality/Testing-Strategy.md`. It does **not** close GAP-018. Representative k6/load execution, Query Store baselines, actual execution plans, pagination-scale checks, and production-like P95/P99 latency measurements remain open until an authorized staging environment and representative dataset are available.

## 17. Official references

- Microsoft Learn — [Efficient Querying (EF Core)](https://learn.microsoft.com/en-us/ef/core/performance/efficient-querying): N+1 behavior, projection, bounded result sets, pagination, and related-data loading.
- Microsoft Learn — [EF Core Interceptors](https://learn.microsoft.com/en-us/ef/core/logging-events-diagnostics/interceptors): relational command interception and diagnostics.
- Microsoft Learn — [SQL Server function mappings (EF Core)](https://learn.microsoft.com/en-us/ef/core/providers/sql-server/functions): `EF.Functions.AtTimeZone` translation.
- Microsoft Learn — [AT TIME ZONE (Transact-SQL)](https://learn.microsoft.com/en-us/sql/t-sql/queries/at-time-zone-transact-sql?view=sql-server-ver17): timezone conversion and daylight-saving behavior.
- Microsoft Learn — [Advanced Performance Topics (EF Core)](https://learn.microsoft.com/en-us/ef/core/performance/advanced-performance-topics): context pooling, compiled queries, and performance techniques that should be measured before use.
- Microsoft Learn — [User-defined function mapping (EF Core)](https://learn.microsoft.com/en-us/ef/core/querying/user-defined-function-mapping): mapping SQL Server built-in functions through EF Core model configuration.
- Microsoft Learn — [CHECKSUM (Transact-SQL)](https://learn.microsoft.com/en-us/sql/t-sql/functions/checksum-transact-sql?view=sql-server-ver17): checksum ordering and collisions; the implementation uses a unique secondary key for total ordering.
- Microsoft Learn — [Monitor Performance by Using the Query Store](https://learn.microsoft.com/en-us/sql/relational-databases/performance/monitoring-performance-by-using-the-query-store?view=sql-server-ver17): plan history and workload runtime statistics.
- Microsoft Learn — [Index Architecture and Design Guide (SQL Server)](https://learn.microsoft.com/en-us/sql/relational-databases/sql-server-index-design-guide): balancing query performance with write and storage costs.
- Microsoft Learn — [ASP.NET Core Best Practices](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/best-practices?view=aspnetcore-10.0): async I/O and avoiding blocking/thread-pool starvation.
- React documentation — [lazy](https://react.dev/reference/react/lazy) and [Suspense](https://react.dev/reference/react/Suspense): on-demand component code loading and a boundary-local fallback.
