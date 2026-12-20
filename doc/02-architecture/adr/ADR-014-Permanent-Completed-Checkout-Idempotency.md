# ADR-014: Permanent Completed Checkout Idempotency

**Status:** Accepted — Owner-Directed Decision (2026-12-20)  
**Date:** 2026-12-20  
**Owner / Approver:** Project Owner  
**Supersedes (partially):** Completed-record reclaim behavior in `AUD-004` / `ADR-005` (transient 24-hour retention for non-completed claims is preserved).

## Context

Under the previous baseline ([ADR-005](./ADR-005-Checkout-Idempotency-and-Inventory-Reservation.md) and `AUD-004`), `CheckoutRequests` stored both the short processing lease (`LeaseExpiresAtUtc`, `60s`) and the idempotency retention window (`ExpiresAtUtc`, `24h`). Once `ExpiresAtUtc <= now`, an expired `CheckoutRequest` row—even when `Status = Completed` and an `Order` had already been committed—could be atomically reclaimed by `CheckoutService.AcquireOrClassifyAsync` or purged by `MaintenanceBackgroundService`.

That created a critical durability gap: if a customer's checkout committed an `Order`, the HTTP response was lost, and the client retried after 24 hours (or after cleanup deleted the transient row), the server could no longer recognize the original `Idempotency-Key` as completed and could create a second duplicate `Order` and inventory reservation.

Note on ADR history: `ADR-005` remains marked `Inferred from implementation — Needs Product and Engineering Approval`. In addition, the XML summary comment in `src/RetailFlow.Domain/Orders/CheckoutRequest.cs` previously cited `ADR-0006 (Accepted 2026-11-26)`, which does not correspond to `ADR-006-ASP.NET-Core-Identity-Adoption.md`. Both discrepancies are preserved in this record and reconciled in source comments without erasing history.

## Decision Drivers

- **Zero duplicate committed orders:** Once an `Idempotency-Key` commits an `Order`, retrying that key must never create a second `Order`, regardless of elapsed time or transient table cleanup.
- **Preserve safe transient recovery:** Expired `InProgress` leases and `Failed` claims without a committed `Order` must still be recoverable using `ClaimToken` fencing and bounded cleanup.
- **Tenant and customer isolation:** Key uniqueness and lookups must remain strictly scoped to `(StoreId, CustomerId, Idempotency-Key)`.
- **Atomic consistency:** Durable completion identity and the `Order` must commit in the same SQL Server transaction.
- **Minimal schema complexity:** Reuse existing `Orders` persistence rather than introducing a separate receipt table with its own cleanup lifecycle.

## Options Considered

1. **Option A — Durable completion columns on `Orders` (Selected):**
   - Add nullable `CheckoutIdempotencyKey` (`nvarchar(128) NULL`) and `CheckoutRequestHash` (`char(64) NULL`) on `dbo.Orders`.
   - Enforce uniqueness with filtered unique index `UX_Orders_StoreId_CustomerId_CheckoutIdempotencyKey` on `(StoreId, CustomerId, CheckoutIdempotencyKey) WHERE [CheckoutIdempotencyKey] IS NOT NULL`.
   - *Pros:* Order and completion identity commit atomically in one `INSERT` within the existing checkout transaction; survives `CheckoutRequests` cleanup permanently; no extra join or separate receipt retention lifecycle; historical Orders remain valid with `NULL`.
   - *Cons:* Adds two nullable columns and one filtered unique index to `dbo.Orders`; raw opaque key is retained alongside the Order (keys must be high-entropy random identifiers, not PII).

2. **Option B — Separate `CheckoutCompletionReceipts` table:**
   - Dedicated table referencing `Orders`.
   - *Pros:* Separates receipt concerns from `Orders`.
   - *Cons:* Extra entity, migration, FK/index, and cross-row cleanup/retention invariants without meaningful benefit for a 1:1 Order creation receipt.

3. **Option C — Keep `CheckoutRequests` completed rows forever:**
   - *Pros:* No new columns on `Orders`.
   - *Cons:* Bloats the hot transient claim table, complicates bounded cleanup queries, and couples operational claim-lease state to permanent business records.

## Decision

The project owner directs the following authoritative contract:

1. **Permanent completed-Order identity:** Every successfully committed customer checkout stores `Order.CheckoutIdempotencyKey` and `Order.CheckoutRequestHash` inside the same SQL Server `ReadCommitted` transaction that inserts `Order`, `OrderItems`, reserves `InventoryItems`, clears `CartItems`, and finalizes `CheckoutRequest`.
2. **Replay lookup order:** `CheckoutService.CheckoutAsync` checks `Orders` by `(StoreId, CustomerId, CheckoutIdempotencyKey)` **before** attempting to insert or reclaim any `CheckoutRequest`.
   - Matching hash → return `Replayed` with the original `OrderDto`.
   - Different hash → return `PayloadMismatch` (`422 checkout_payload_mismatch`).
3. **Never reclaim completed rows:** `CheckoutService.AcquireOrClassifyAsync` explicitly forbids Atomic Reclaim of any `CheckoutRequest` with `Status == CheckoutRequestStatus.Completed`, even if `ExpiresAtUtc <= now` (defense-in-depth for legacy rows whose `Order` may not have been backfilled).
4. **Preserve transient 24-hour contract:** `CheckoutRequest.DefaultLeaseDuration` (`60s`), `DefaultRetentionDuration` (`24h`), `LeaseRecoveryRetentionGrace` (`5m`), `ClaimToken` fencing, read-after-error independent-scope reconciliation, bounded cleanup batches, and atomic reclaim of expired **non-completed** (`Failed` or stale `InProgress`) claims remain unchanged.
5. **Non-mutating resolution endpoint:** `POST /api/stores/{slug}/checkout/resolve` is customer-authorized, store-scoped, tenant-claim validated, `no-store` cached, and non-mutating. It distinguishes:
   - `Completed` (1)
   - `InProgress` (2) — active lease
   - `DefinitivelyNotCommitted` (3) — failed before commit within retention
   - `Unresolved` (4) — missing row, broken `Completed` reference, or unprovable legacy state
   - `SafeToRetrySameOperation` (5) — expired `InProgress` lease with no committed `Order`; safe to retry the same key/payload under claim fencing.
6. **Key scope, representation, and exact binary collation:**
   - Scope is `(StoreId, CustomerId, Idempotency-Key)`.
   - Frontend generates keys with `crypto.randomUUID()` (high-entropy, no PII).
   - Both `Orders.CheckoutIdempotencyKey` and `CheckoutRequests.IdempotencyKey` explicitly use SQL Server binary collation `Latin1_General_100_BIN2` (via migration `20261220143421_UseBinaryCollationForCheckoutIdempotencyKeys`), aligning SQL Server equality and unique-index enforcement with C# `StringComparison.Ordinal` exact opaque-key semantics.
   - `Order-Key-ABC` and `order-key-abc` are therefore treated as distinct opaque keys across application lookups, SQL queries, and unique indexes.
7. **Legacy completed-row cleanup safety:**
   - `MaintenanceBackgroundService.DeleteExpiredCheckoutRequestsAsync` deletes an expired `Completed` `CheckoutRequest` row **only** when a matching durable `Order` exists with identical `Id`, `StoreId`, `CustomerId`, `CheckoutIdempotencyKey` (`Latin1_General_100_BIN2`), and exact `CheckoutRequestHash == RequestHash`. This full predicate is repeated in both candidate selection and `ExecuteDeleteAsync`. Un-backfilled or hash-mismatched legacy `Completed` rows are preserved as evidence.

## Consequences & Risks

- **Superseded behavior:** Only the completed-record reclaim behavior of `AUD-004` / `ADR-005` is superseded. The two expiration tests asserting reclaim of completed rows after 24 hours are updated to assert permanent replay (1 Order, 1 inventory reservation).
- **Historical data limitation:** Legacy `Orders` created before migration `20261220134235_AddOrderDurableCheckoutIdempotency` whose `CheckoutRequests` rows were already purged cannot be backfilled. `ResolveCheckoutAsync` safely returns `Unresolved` for such keys; it never assumes non-creation.
- **Migration & rollback:**
  - `Up()` adds nullable columns, performs deterministic `ROW_NUMBER()` backfill strictly for provable `Completed` (`Status = 2`) rows with unique `(StoreId, CustomerId, IdempotencyKey)` and `OrderId`, and creates filtered unique index `UX_Orders_StoreId_CustomerId_CheckoutIdempotencyKey`.
  - `Down()` drops the index and columns, which is destructive to durable completed-order idempotency metadata. **Do not run `Down()` on Production without an approved backup/restore and recovery plan.**
  - Forward migrations are **not** executed against Production or shared databases without explicit owner authorization.
- **Security & privacy:** Clients must not place PII in `Idempotency-Key`. The storefront uses random UUID v4 values.

## Evidence & Verification

- `CODE:`
  - `src/RetailFlow.Domain/Orders/Order.cs`
  - `src/RetailFlow.Domain/Orders/CheckoutRequest.cs`
  - `src/RetailFlow.Application/Orders/OrderContracts.cs`
  - `src/RetailFlow.Infrastructure/Orders/CheckoutService.cs`
  - `src/RetailFlow.Infrastructure/Persistence/Configurations/OrderConfiguration.cs`
  - `src/RetailFlow.Infrastructure/Persistence/Migrations/20261220134235_AddOrderDurableCheckoutIdempotency.cs`
  - `src/RetailFlow.Api/Orders/CustomerOrderEndpoints.cs`
  - `web/src/api/endpoints/customer.api.ts`
  - `web/src/features/cart/state/checkout-operation.ts`
  - `web/src/features/cart/pages/CartCheckoutPage.tsx`
  - `web/src/features/cart/components/CheckoutPanel.tsx`
- `TEST:`
  - `tests/RetailFlow.Api.IntegrationTests/DurableCheckoutResolutionTests.cs`
  - `tests/RetailFlow.Api.IntegrationTests/CheckoutIdempotencyExpirationTests.cs`
  - `web/src/features/cart/pages/CartCheckoutPage.test.tsx`
  - `web/src/features/cart/state/checkout-operation.test.ts`
  - `web/e2e/checkout-recovery.spec.ts`
- `STANDARD:`
  - RFC 9110 — HTTP Semantics: https://www.rfc-editor.org/rfc/rfc9110.html
  - IETF `draft-ietf-httpapi-idempotency-key-header-09` (Internet-Draft, not finalized RFC): https://datatracker.ietf.org/doc/html/draft-ietf-httpapi-idempotency-key-header-09
  - Microsoft Learn — EF Core Using Transactions: https://learn.microsoft.com/en-us/ef/core/saving/transactions
  - Microsoft Learn — SQL Server Filtered Indexes: https://learn.microsoft.com/en-us/sql/relational-databases/indexes/create-filtered-indexes
  - Stripe API Docs — Idempotent Requests (guidance on random high-entropy keys, no PII): https://docs.stripe.com/api/idempotent_requests
  - MDN — `Window.sessionStorage`: https://developer.mozilla.org/en-US/docs/Web/API/Window/sessionStorage
