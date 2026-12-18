# Phase 3 — Database-Enforced COD Ledger Append-Only Integrity

## Objective

Enforce the existing FIN-004 append-only ledger contract at the SQL Server boundary, including writes that bypass EF Core and the domain model.

## Current domain behavior and required compatibility

`CodCollectionLedgerEntry` exposes no general mutation API for financial facts. The one intentional operational mutation is `AttachToSession`, which permits an unsettled entry to be assigned to a cash reconciliation session. `FinancialOperationsService.OpenSessionAsync` performs this transition as part of session creation.

An unconditional UPDATE prohibition would break cash reconciliation. The database guard therefore preserves exactly one allowed transition: `CashSessionId` from NULL to a non-NULL session ID, once. It rejects reassignment or detachment after attachment.

## Database enforcement

Migration `20261218140000_EnforceCodLedgerAppendOnly` creates `dbo.TR_CodCollectionLedgerEntries_AppendOnly` as an AFTER UPDATE, DELETE trigger.

- DELETE is rejected for all ledger rows.
- Changes to StoreId, OrderId, EntryType, ExpectedAmount, CollectedAmount, CurrencyCode, CollectionReference, ParentEntryId, ActorUserId, Reason, IdempotencyKey, and OccurredAtUtc are rejected.
- The first NULL-to-session CashSessionId attachment is permitted to preserve the cash reconciliation workflow.
- The trigger is set-based and checks all affected rows, not only a single-row update.
- Errors use SQL Server application error numbers 51030 and 51031.

The trigger uses the SQL Server `inserted` and `deleted` logical tables and is executed in the same transaction as the DML statement. The guard therefore rolls back the attempted mutation when the invariant is violated. Its zero-row fast path checks `ROWCOUNT_BIG()` before `SET NOCOUNT ON`, because SQL Server `SET <option>` statements reset `@@ROWCOUNT`; reversing that order would silently bypass the guard. The integration test also disables the trigger only inside its isolated disposable-database cleanup and re-enables it in a `finally` block.

## Verification

`Sql_Ledger_Adjustments_Idempotency_And_Session_Reconciliation_With_IfMatch` already exercises the supported cash-session attachment path. It now additionally attempts a direct SQL UPDATE of `CollectedAmount` and a direct SQL DELETE, asserting that SQL Server rejects both. These operations intentionally bypass EF Core tracking and domain methods.

## Operational boundary

This trigger is a database-level DML guard, not protection against privileged database administrators. SQL Server documentation notes that triggers can be disabled or dropped by principals with ALTER permission, and TRUNCATE TABLE does not fire DML triggers. Production application credentials must therefore not receive ALTER/CONTROL permissions on the ledger table or schema; schema changes must remain restricted to the deployment identity.

Keep the trigger short and free of external I/O. Any future ledger mutation requirement must be modeled as a compensating append-only entry rather than rewriting historical financial facts.

## References

- SQL Server DML triggers: https://learn.microsoft.com/en-us/sql/relational-databases/triggers/dml-triggers
- `inserted` and `deleted` tables: https://learn.microsoft.com/en-us/sql/relational-databases/triggers/use-the-inserted-and-deleted-tables
- Delete or disable DML triggers and required permissions: https://learn.microsoft.com/en-us/sql/relational-databases/triggers/delete-or-disable-dml-triggers
- EF Core migrations: https://learn.microsoft.com/en-us/ef/core/managing-schemas/migrations/
