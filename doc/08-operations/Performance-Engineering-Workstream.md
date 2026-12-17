# RetailFlow — Performance Engineering Workstream

**Date:** 2026-12-17  
**Status:** In progress  
**Baseline inspected:** `main` at `b219b3da5294e64010a5dc8ea5e889f9aecef8aa`  
**Implementation branch:** `feature/perf-01-return-restock-batching`

## 1. Engineering policy

Performance changes must be evidence-led. A query that contains a correlated subquery is not automatically an N+1 problem; it may still be one SQL command. Conversely, an awaited query inside a per-item loop is a likely N+1 pattern and must be measured at the database-command boundary.

For each finding:

1. Identify the source path and the input-size-dependent work.
2. Count database commands and inspect generated SQL.
3. Preserve tenant predicates, domain invariants, concurrency, transaction boundaries, and audit records.
4. Add regression coverage for both query growth and business correctness.
5. Use SQL Server Query Store and execution plans before adding/changing indexes or claiming a latency improvement.

## 2. PERF-01 — Customer return inspection restock N+1

**Finding:** Confirmed in source before the change.

**Source:** `src/RetailFlow.Infrastructure/Returns/CustomerReturnService.cs`, `ApplyInspectionAndRestockAsync`.

For every return line marked `Restockable`, the old implementation awaited:
- one `InventoryItems` lookup; and
- one `InventoryCountLockGuard` query against `StockCountLines` when the inventory row existed.

For N restockable lines with corresponding inventory rows, this produced **2N per-line SELECT commands**, in addition to the fixed return/order reads. The loop serialized those database round trips.

### Implementation

The implementation on this branch now:

- Collects all restockable return lines first.
- Loads inventory rows for the distinct product IDs in one tracked query, scoped by `StoreId`.
- Resolves each line against the composite in-memory key `(ProductId, VariantId)`.
- Calls the existing batch overload of `InventoryCountLockGuard` once for matching inventory rows.
- Uses a `HashSet` in the lock guard for constant-time in-memory target membership checks.
- Applies the same domain `AdjustOnHand` operation and creates one traceable `InventoryAdjustment` per restockable line.
- Keeps the existing transaction in `InspectAsync`, the active-lease predicate, the behavior for missing inventory rows, and the final `SaveChangesAsync`.

The intended query shape is now constant with respect to the number of restockable lines: at most one inventory read and one active-count-lock read for the batch.

### Regression test

Added to `tests/RetailFlow.Api.IntegrationTests/ReturnsAndStockCountSqlAndSecurityTests.cs`:

`Returns_Inspection_Batches_Inventory_And_Lock_Reads_For_Multiple_Restockable_Lines`

The test creates three restockable lines, uses an EF Core `DbCommandInterceptor` to count database reader commands referencing `InventoryItems` and `StockCountLines`, and asserts one read for each table. It also verifies all three inventory balances increase and three inventory adjustment records are persisted.

**Execution status:** Test authored. Runtime execution and CI result are pending; do not treat PERF-01 as verified until the SQL Server integration test passes.

## 3. PERF-02 — Merchant notification outbox recipient N+1

**Finding:** Confirmed in source before the change.

**Source:** `src/RetailFlow.Infrastructure/Notifications/MerchantNotificationOutboxProcessor.cs`, `ProcessClaimedEventAsync`.

The worker first resolves the active `MerchantOwner` IDs for a store in one query. The old implementation then performed one inbox `AnyAsync` read and one `SaveChangesAsync` per recipient. For R recipients, the inbox dispatch therefore issued R existence reads and R save operations after the recipient query.

### Implementation

The implementation on this branch now:

- Loads all existing `RecipientUserId` values for the event's `StoreId` + `DeduplicationKey` in one query.
- Builds only the missing notifications in memory.
- Uses `AddRange` and one `SaveChangesAsync` for the normal path, allowing EF Core's SQL Server batching.
- Preserves the database unique constraint as the final idempotency boundary.
- Handles a concurrent lease-recovery race by clearing failed tracked inserts, re-reading the persisted recipients once, and falling back to the previous per-recipient unique-key guard only for recipients that remain missing.

The normal-path inbox existence-read count is now constant with respect to the number of recipients: one query for any non-empty recipient set.

### Regression test

Added to `tests/RetailFlow.Api.IntegrationTests/MerchantNotificationsSqlAndSecurityTests.cs`:

`Sql_Outbox_Batches_Inbox_Deduplication_Reads_For_Multiple_Recipients`

The test seeds four active MerchantOwner recipients in one store, instruments EF Core SQL Server commands, processes one claimed event, asserts exactly one SELECT against `MerchantNotifications`, and verifies four distinct inbox rows plus the completed outbox state.

**Execution status:** Test authored. Runtime SQL integration and CI result are pending.

## 4. Additional source-level candidates — not changed in PERF-01

These are candidates for separate evidence and implementation work. They are not labelled as measured bottlenecks.

| Priority | Area | Observed shape | Next evidence required |
|---|---|---|---|
| P1 | `MerchantOverviewService.BuildActionCenterAsync` — delayed fulfillment | Reads the in-flight order set into application memory, then applies age thresholds and sorting in C#. | Capture generated SQL and compare row count / logical reads against the number of delayed rows; move filtering/aggregation to SQL only if the translated semantics match. |
| P1 | `MerchantOverviewService` — inventory snapshot; `MerchantReportsService` — inventory report | Materializes one projection for every store product and performs aggregate counters in application memory. | Test large-store cardinalities, measure allocated memory and SQL reads, then evaluate server-side conditional aggregation while preserving variant and archived-product rules. |
| P1 | `MerchantCatalogService.BulkUpdateProductStateAsync` | Processes each requested product by calling an individual state-change method, resulting in a per-item read/write cycle. | Preserve partial-success and per-item rowversion semantics; establish whether request size and latency justify a dedicated batch design before changing transaction boundaries. |
| P2 | `PublicCatalogQueryService.GetProductsAsync` — random sort | Loads all matching product IDs before shuffling and selecting one page. | Define the required stability/seed semantics and compare bounded SQL sampling or deterministic hash ordering; avoid silently changing pagination semantics. |
| P2 | `PublicCatalogQueryService.GetFilterFacetsAsync` | Executes a fixed sequence of separate min/max/count/facet queries. This is not per-row N+1. | Capture request-level query count and Query Store data; combine only where the plan and result semantics remain clear. |
| P2 | Merchant inventory movement projections | Uses multiple correlated scalar subqueries per returned row in a single SQL statement. | Inspect actual execution plan and logical reads; do not call this N+1 without evidence of multiple round trips. |

## 4. Measurement and database tuning rules

- Use EF Core command interception/logging to observe command count and duration in a controlled test or diagnostic environment.
- Use SQL Server Query Store to identify frequent and resource-intensive queries, compare plan history, and inspect runtime statistics and wait categories.
- Inspect actual execution plans and existing indexes before introducing migrations.
- Do not add speculative or duplicate indexes. Indexes consume storage and add write-maintenance cost; tune from the actual workload and existing index definitions.
- Compare representative small, medium, and large tenant datasets. A query-count improvement alone does not prove lower CPU, logical reads, or end-to-end latency.

**Governance:** This is a scoped remediation under the repository's existing `GAP-018` Performance & Load validation gap in `doc/07-quality/Testing-Strategy.md`. It does not close `GAP-018`; workload profiling, query-plan/index validation, pagination-scale checks, and representative load tests remain open.

## 5. Official references

- Microsoft Learn — [Efficient Querying (EF Core)](https://learn.microsoft.com/en-us/ef/core/performance/efficient-querying): N+1 behavior, projections, limiting result sets, pagination, indexes, and related-data loading.
- Microsoft Learn — [Interceptors (EF Core)](https://learn.microsoft.com/en-us/ef/core/logging-events-diagnostics/interceptors): relational command interception and per-`DbContext` registration.
- Microsoft Learn — [Monitor Performance by Using the Query Store (SQL Server)](https://learn.microsoft.com/en-us/sql/relational-databases/performance/monitoring-performance-by-using-the-query-store?view=sql-server-ver17): query/plan history and runtime statistics for workload-based tuning.
- Microsoft Learn — [Index Architecture and Design Guide (SQL Server)](https://learn.microsoft.com/en-us/sql/relational-databases/sql-server-index-design-guide): balancing query speed, index maintenance cost, and storage; use workload evidence rather than speculative indexes.
