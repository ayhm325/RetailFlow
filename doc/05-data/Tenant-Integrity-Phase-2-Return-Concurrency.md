# Phase 2 — Concurrent Return Quantity Allocation

## Objective

Prevent two concurrent return requests from allocating the same remaining quantity of an order item. Phase 1 establishes tenant-scoped relational integrity; this phase closes the separate read-check-insert race in CustomerReturnService.CreateReturnAsync.

## Root cause

The previous flow aggregated quantities from existing non-rejected returns and then inserted a new return. Without serialization, two SQL Server transactions could both read the same prior total and independently pass the alreadyReturned + requested <= ordered guard.

## Decision

Serialize return creation at the order boundary:

1. Begin an explicit EF Core transaction for SQL Server.
2. Acquire an update lock on the owning Orders row using UPDLOCK, HOLDLOCK.
3. Run the existing tenant-scoped order eligibility checks and aggregate existing non-rejected return quantities while the lock is held.
4. Insert the return and its items, save, and commit.
5. If validation or persistence fails, disposing the uncommitted transaction rolls it back.

This deliberately serializes return creation for the same order, not across an entire store. Different orders remain independent. No schema or migration change is required.

The implementation uses SQL Server-specific locking because SQL Server is the production/test relational provider. It does not silently claim equivalent concurrency guarantees for non-SQL Server providers; the lock path is enabled only when the EF provider is SQL Server.

## Verification

Returns_ConcurrentRequests_CannotOverAllocateSameOrderItem starts two independent DbContexts against the same SQL Server order, each requesting the final available unit. The required outcome is exactly one successful request, one business-rule rejection, and one persisted unit returned in total.

The existing sequential over-return and returns lifecycle tests remain regression coverage.

## Trade-offs and operational notes

- The lock is intentionally scoped to one order row, providing a simple serialization point with bounded contention.
- UPDLOCK prevents two competing readers from both proceeding with an update-intent lock; HOLDLOCK retains the lock through transaction completion.
- Keep the transaction short: perform no network calls or external side effects while it is open.
- If return creation later introduces external I/O, move that work outside the locked transaction and preserve the same atomic database invariant.

## References

- Microsoft SQL Server table hints: https://learn.microsoft.com/en-us/sql/t-sql/queries/hints-transact-sql-table
- Microsoft SQL Server transaction locking and row versioning: https://learn.microsoft.com/en-us/sql/relational-databases/sql-server-transaction-locking-and-row-versioning-guide
- EF Core transactions: https://learn.microsoft.com/en-us/ef/core/saving/transactions
