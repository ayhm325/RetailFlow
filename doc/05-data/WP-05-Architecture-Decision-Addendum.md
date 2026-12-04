# WP-05 — Architecture Decision Addendum: Checkout Transaction Reordering & Rollback Safety

> [!NOTE] Reconciled Status (2026-12-04)
> This historical addendum is preserved as an engineering record. Both `WP-05` (`CheckoutService` transaction reordering) and `WP-05M` (`20261203122500_WP05M_AddCheckoutRequestOrderForeignKey`) are implemented in `feature/wp-b-supply-chain` (`1a20b7a6d95e46837a7afdd270742c3213be1dcd`). See [Database-Architecture.md](./Database-Architecture.md) and [EF-Migrations.md](./EF-Migrations.md) for current schema state.

- **Status:** Approved (`Gate A4` Approved + `Gate D` Approved by Project Owner, 2026-12-01)
- **Work Package:** WP-05 (`RetailFlow.Infrastructure.Orders.CheckoutService`)
- **Amends / Supersedes:** Earlier descriptions of a bounded 5-second rollback token in `ADR-005` / Phase 7.1 planning notes for `CheckoutService` rollback execution.

---

## 1. Context & Problem

Prior to WP-05, `CheckoutService.CheckoutAsync` began an explicit `IsolationLevel.ReadCommitted` transaction and executed the final fenced `CheckoutRequests` update (`ExecuteUpdateAsync` setting `OrderId`, `Status = Completed`, `CompletedAtUtc`, `ExpiresAtUtc`) **before** calling `SaveChangesAsync` to persist `Order`, `OrderItems`, `InventoryItems` reservations, and `CartItems` deletions. Because `ExecuteUpdateAsync` bypasses the EF Core `ChangeTracker` and executes immediately against SQL Server, `CheckoutRequests.OrderId` was written before the referenced `Orders` row existed—making the sequence incompatible with the planned composite foreign key `CheckoutRequests(StoreId, OrderId) -> Orders(StoreId, Id)` (`M3`).

Additionally:
1. Lost-lease rollback called `tx.RollbackAsync(cancellationToken)` using the caller's HTTP request token, risking skipped rollback on client cancellation.
2. Exception handlers called `_dbContext.ChangeTracker.Clear()` and reused the original `DbContext` after failed/uncertain transactions.
3. A broad `catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)` around the transaction block could convert unexpected persistence/provider exceptions into HTTP 422 (`BusinessRuleFailed`).

---

## 2. Accepted Decisions (`Gate A4` + `Gate D`)

### 2.1 Explicit Transaction Ordering
All Checkout finalization mutations remain inside a single explicit SQL Server transaction (`IsolationLevel.ReadCommitted`) in the following order:

`BeginTransactionAsync -> SaveChangesAsync -> Fenced ExecuteUpdateAsync -> CommitAsync`

- `SaveChangesAsync` persists `Order`, `OrderItems`, `InventoryItem` reservations, and `CartItem` deletions uncommitted inside the transaction.
- `ExecuteUpdateAsync` then executes the fenced completion update on `CheckoutRequests` (`Id == ClaimId && ClaimToken == activeClaim.ClaimToken && Status == InProgress && LeaseExpiresAtUtc > completionNow`).
- `fencedRows == 1`: `commitAttempted = true`, followed by `tx.CommitAsync(cancellationToken)`.
- `fencedRows == 0`: lease was lost or reclaimed; `tx.RollbackAsync(CancellationToken.None)` rolls back all uncommitted writes.
- `fencedRows > 1`: throws `InvalidOperationException` and triggers full-transaction rollback.

### 2.2 Corrected Rollback Semantics (Supersedes Bounded-Rollback-Token Description)
- Explicit full-transaction rollback uses `await tx.RollbackAsync(CancellationToken.None)` so HTTP request cancellation cannot prevent rollback from starting.
- **Supersession notice:** Earlier documentation describing a bounded 5-second rollback timeout is **superseded**. Inspection of `Microsoft.Data.SqlClient` `6.1.7` (`SqlTransaction`) and .NET `10.0` `DbTransaction` shows that `SqlTransaction` does not override `RollbackAsync`, `CommitAsync`, or `DisposeAsync`; the inherited `DbTransaction` defaults can delegate to synchronous `Rollback`/`Commit`. Therefore, `CancellationToken` cannot guarantee that an in-flight SQL Server rollback is interrupted or bounded in 5 seconds.
- `CheckoutService` tracks `txStarted`, `commitAttempted`, `commitConfirmed`, `rollbackAttempted`, `rollbackConfirmed`, and `leaseLost`.
- If explicit rollback throws, both the original exception and rollback exception are preserved (`AggregateException`) and logged, no further commands are issued on the original `_dbContext`, and transaction disposal completes before reconciliation.

### 2.3 Fresh DI Scope & `DbContext` Terminal Semantics
- After any failed or uncertain transaction, the original `_dbContext` is treated as terminal for the Checkout operation (`ChangeTracker.Clear()` is never used for recovery).
- Reconciliation (`ReconcileInNewScopeAsync`) and failure-state marking (`TryMarkClaimFailedInNewScopeIfOwnedAsync`) execute in a fresh `IServiceScopeFactory.CreateAsyncScope()` with a fresh `RetailFlowDbContext` **only after** the transaction scope has exited and disposed.
- A claim is marked `Failed` (fenced by `ClaimId + ClaimToken + Status == InProgress`) **only** when the failure occurred before `BeginTransactionAsync` or when `rollbackConfirmed && !commitAttempted`. Uncertain commit or uncertain rollback outcomes never overwrite the claim as `Failed`.

### 2.4 Domain vs. Persistence Errors, Retry Strategy, MARS, and `XACT_ABORT`
- Expected domain exceptions (`InventoryItem.Reserve`, `OrderItem.Create`, `Order.Create`) are caught specifically in the pre-transaction preparation step and mapped to `BusinessRuleFailed` (HTTP 422). Unexpected persistence/provider exceptions propagate as system failures.
- `EnableRetryOnFailure` remains disabled, production MARS defaults are unchanged (proven safe with both `MultipleActiveResultSets=False` and `MultipleActiveResultSets=True` via full-transaction rollback without relying on savepoints), and `SET XACT_ABORT ON` is not added.

### 2.5 Transaction Disposal Exception Preservation & Provider-Level Fallback Cleanup (F-01, Alternative D)
- Transaction disposal (`await tx.DisposeAsync()`) runs inside an explicit `finally` block rather than an unguarded `await using` block.
- In EF Core `10.0.15` (`RelationalTransaction.DisposeAsync`), `_disposed = true` is set *before* `_dbTransaction.DisposeAsync()`. If `_dbTransaction.DisposeAsync()` throws, `ClearTransactionAsync()` is skipped, leaving `CurrentTransaction` attached and the underlying `SqlConnection` open.
- When `tx.DisposeAsync()` throws:
  - If a primary exception is active, the disposal exception is logged and recorded in `primaryTxException.Data["TransactionDisposeException"]`, preserving `primaryTxException` and its exact runtime type.
  - `CheckoutService` attempts best-effort cleanup via `await _dbContext.Database.CloseConnectionAsync()` (without disposing the DI-owned `_dbContext` or calling `ChangeTracker.Clear()`), catching and logging any close exception (`TransactionCloseException`). No bounded execution time is claimed for `CloseConnectionAsync()`.
  - Cleanup confirmation is verified via `_dbContext.Database.CurrentTransaction is null && _dbContext.Database.GetDbConnection().State == ConnectionState.Closed`, tracked as `transactionCleanupUnconfirmed`.
  - If `transactionCleanupUnconfirmed` is `true`, all outer exception paths (`OperationCanceledException`, `DbUpdateConcurrencyException`, `Exception`) skip `ReconcileInNewScopeAsync` (avoiding lock-wait blocking on uncommitted `CheckoutRequests` rows under `RCSI=OFF`), never mark the claim `Failed`, never translate to `ConcurrentInFlight` or business conflicts, and propagate the original failure so the owning DI scope (`RetailFlowDbContext` owns its `SqlConnection` via `options.UseSqlServer(connectionString)` in `DependencyInjection.cs`) disposes the connection and releases locks.
  - If `tx.DisposeAsync()` throws without an earlier exception (`primaryTxException is null`), it is logged, fallback close runs, and the disposal exception is rethrown into the outer reconciliation/propagation path so it is never silently treated as success.

### 2.6 Post-Commit Caller Cancellation Semantics (F-02)
- When `OperationCanceledException` is caught with `cancellationToken.IsCancellationRequested`, `CheckoutService` reconciles in a fresh DI scope after transaction disposal:
  - If reconciliation finds `Completed`, `CheckoutService` returns `CheckoutOutcomeStatus.Replayed` (`200 OK`) with the persisted order.
  - If reconciliation finds `StillInProgress` (even when `commitAttempted == true`) or `Inconclusive`, `CheckoutService` propagates `OperationCanceledException` (standard caller-cancelled semantics), never marks the claim `Failed`, and never retries `Order` creation or `InventoryItem` reservation.
