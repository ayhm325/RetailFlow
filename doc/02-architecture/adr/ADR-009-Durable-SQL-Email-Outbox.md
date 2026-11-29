# ADR-009: Durable SQL-Backed Transactional Email Outbox (F-06)

**Status:** Accepted — Independently Reviewed & Approved for Integration  
**Date:** 2026-11-29  
**Owner / Approver:** Project Owner Approved (2026-11-29); Independently Reviewed & Approved for Integration (2026-11-29)

## Context
`F-06` identified a response-time side-channel in `RequestPasswordResetAsync` (`POST /api/stores/{slug}/auth/forgot-password`, `POST /api/platform/auth/forgot-password`) and `RequestEmailConfirmationAsync` (`POST /api/stores/{slug}/auth/resend-confirmation`): eligible requests awaited Identity token generation and synchronous SMTP I/O (`SmtpEmailSender.SendMailAsync`, up to `15s` default / `120s` max timeout) before returning `202 Accepted`, whereas unknown, inactive, already-confirmed, or cooldown-throttled requests returned immediately (~2–5ms).

## Decision Drivers
- Remove synchronous SMTP I/O and token generation from the HTTP request path without sacrificing delivery durability across process restarts or deployments.
- Preserve `ADR-008` dual-bucket cooldown atomicity (`Account` + `Recipient` in one `ReadCommitted` transaction with deterministic `sys.sp_getapplock` and SQL `SYSUTCDATETIME()`).
- Store zero plaintext emails, reset/confirmation tokens, URLs, or SMTP credentials in the outbox table; generate Identity tokens only in the worker immediately before sending.
- Enforce strict per-job tenant isolation (`IdentityLookupScope.ForStore(storeId)` or `IdentityLookupScope.ForPlatform()` — never `ForSystemProvisioning()`).
- Provide bounded retries, lease recovery, and dead-lettering without external brokers (Redis/RabbitMQ).

## Options Considered
1. **Option A — Minimum Delay / Dummy Work Only:** Still blocks Kestrel threads on variable SMTP latency (`15s+`) or degrades all callers to worst-case latency. Rejected.
2. **Option B — In-Memory Bounded `Channel<T>` Queue:** Removes SMTP from HTTP, but pending jobs are lost on crash/restart after cooldown is already consumed, and lacks cross-instance coordination. Rejected.
3. **Option C — Durable SQL-Backed Transactional Outbox (`dbo.EmailOutboxMessages`) + `EmailOutboxBackgroundService`:** Atomically enqueues a PII-free, token-free job inside the `ADR-008` cooldown transaction, dispatches asynchronously in a multi-instance worker, and applies a `100ms` async response floor (`TimeProvider`) to mask residual pre-SMTP SQL timing differences. Selected.

## Decision
1. **Persistence (`dbo.EmailOutboxMessages`):**
   - Columns: `Id (PK)`, `UserId`, `StoreId?` (`NULL` = Platform), `Purpose` (`1=PasswordReset, 2=EmailConfirmation`), `SecurityStampHash` (`binary(32)`, SHA-256 of `SecurityStamp` at enqueue time), `Status` (`1=Pending, 2=Processing, 3=Completed, 4=Cancelled, 5=DeadLettered`), `CreatedAtUtc`, `NextAttemptAtUtc`, `AttemptCount`, `ClaimToken?`, `LeaseExpiresAtUtc?`, `CompletedAtUtc?`, `DeadLetteredAtUtc?`, `TerminalAtUtc?` (`datetimeoffset(3)`), `LastFailureCode?` (`nvarchar(64)`).
   - Check constraint `CK_EmailOutboxMessages_TerminalAtUtc`: `Pending`/`Processing` require `TerminalAtUtc IS NULL`; `Completed`/`Cancelled`/`DeadLettered` require `TerminalAtUtc IS NOT NULL`.
   - Indexes: `IX_EmailOutboxMessages_Status_NextAttemptAtUtc`, `IX_EmailOutboxMessages_Status_LeaseExpiresAtUtc`, and filtered retention index `IX_EmailOutboxMessages_Status_TerminalAtUtc_Id` (`WHERE [Status] IN (3, 4, 5) AND [TerminalAtUtc] IS NOT NULL`).
   - **Foreign Keys:** Logical references only (`UserId`, `StoreId?`) without physical FKs to `AspNetUsers` or `Stores` (matching `SessionTickets` and `CheckoutRequests`), avoiding delete-cascade/restrict cycles while worker validation enforces live user/store/SecurityStamp checks.
2. **Atomic Enqueue (`SqlEmailCooldownStore.TryReserveAndEnqueueOutboxAsync`):**
   - Acquires Account + Recipient `sp_getapplock` locks, reads `SYSUTCDATETIME()`, reserves both cooldown buckets, and inserts the `EmailOutboxMessages` row via parameterized `DbCommand` inside ONE `ReadCommitted` transaction.
   - If either cooldown rejects, no outbox row is inserted; if outbox insert fails, both cooldown reservations roll back.
3. **Worker (`EmailOutboxBackgroundService` + `EmailOutboxProcessor`):**
   - Defaults (RetailFlow operational targets): `PollIntervalMilliseconds = 2000`, `MaxConcurrentDeliveries = 4`, `MaxAttempts = 5`, `LeaseSeconds = 150` (validated `>= Email:TimeoutSeconds + 15` via `ValidateOnStart()`), `RetryDelaySeconds = [30, 120, 600, 1800]`.
   - Short claim transaction serialized via `sys.sp_getapplock` (`RetailFlow:EmailOutbox:Claim`, `1000ms`), zero SMTP inside SQL transactions, status transitions guarded by `ClaimToken` + `Status = Processing`.
   - Fresh `AsyncServiceScope` per job; sets `IdentityLookupScope.ForStore(storeId)` (after verifying active Store) or `IdentityLookupScope.ForPlatform()`; validates `IsActive`, `StoreId` match, constant-time `SecurityStampHash` equality, and `!EmailConfirmed` (for confirmation) before generating the Identity token and calling `IRetailFlowEmailSender`.
4. **HTTP Response-Time Floor (`100ms`):**
   - `AuthService.RequestPasswordResetAsync` and `RequestEmailConfirmationAsync` enforce `MinimumResponseMilliseconds = 100` using `TimeProvider` + `Task.Delay` (non-blocking) for all syntactically valid requests (mitigating residual pre-SMTP DB timing differences, not claiming mathematical constant-time).
   - `EmailOutboxOptionsValidator` enforces `100..5000` in non-Development environments (`Staging`/`Production`) via `ValidateOnStart()`, while permitting `0..5000` in `Development` for test isolation.
5. **Approved Terminal Retention & Bounded Cleanup (`F06-OPS-01`, Approved 2026-11-29):**
   - Fixed Project Owner policy (non-configurable): `Completed` retained **30 days**, `Cancelled` retained **30 days**, `DeadLettered` retained **90 days** from `TerminalAtUtc` (`TerminalAtUtc <= cutoff` in SQL Server UTC `SYSUTCDATETIME()`), then **permanently deleted** (`archive` is explicitly not part of the approved policy). `Pending` and `Processing` have no automatic expiry and are never deleted by retention.
   - `EmailOutboxRetentionProcessor` + `EmailOutboxRetentionBackgroundService` (`TimeProvider` + `PeriodicTimer`) run one bounded sweep at startup and once every **24 hours**, deleting up to `500` rows/batch × `10` batches/sweep (`5,000` rows max/sweep) ordered by `TerminalAtUtc ASC, Id ASC`, with one scoped `RetailFlowDbContext` + `ReadCommitted` transaction per batch serialized by transaction-owned `sys.sp_getapplock` (`RetailFlow:EmailOutbox:Retention`).
   - Legacy backfill (`20261129113438_F06_AddEmailOutboxRetention`): `Completed` uses `COALESCE(CompletedAtUtc, CreatedAtUtc)`, `DeadLettered` uses `COALESCE(DeadLetteredAtUtc, CreatedAtUtc)`, `Cancelled` uses migration-time SQL UTC (granting a full 30-day window), and active rows remain `NULL`.

## Consequences & Risks
- **At-Least-Once Delivery:** The outbox guarantees at-least-once processing, not exactly-once SMTP delivery. If the process crashes after `SmtpClient.SendMailAsync` succeeds on the SMTP server but before SQL records `Completed`, lease expiration will recover and re-send the email on retry.
- **Terminal Outbox Retention (`F06-OPS-01`):** Retention implementation (`TerminalAtUtc`, migration, `EmailOutboxRetentionProcessor`, `EmailOutboxRetentionBackgroundService`) is independently reviewed and approved for integration (`8/8` retention tests, `20/20` outbox tests, `360/360` sequential API tests). Because permanent deletion is approved without archive, expired terminal audit rows are unrecoverable after 30/90 days.
- **Stale Email Change:** If a user changes their email address between enqueue and delivery, `SecurityStampHash` mismatch (or policy) cancels delivery rather than persisting old email addresses in the outbox.
- **Migration & Rollback:** Additive migrations `20261129102029_F06_AddEmailOutboxMessages` and `20261129113438_F06_AddEmailOutboxRetention`. Rolling back `20261129113438_F06_AddEmailOutboxRetention.Down()` removes only `IX_EmailOutboxMessages_Status_TerminalAtUtc_Id`, `CK_EmailOutboxMessages_TerminalAtUtc`, and `TerminalAtUtc` (preserving all rows). Rolling back to `20261129083303_SEC01_AddEmailCooldownReservations` executes `20261129102029_F06_AddEmailOutboxMessages.Down()`, which drops **only** `dbo.EmailOutboxMessages` (preserving `dbo.EmailCooldownReservations`, `dbo.AspNetUsers`, and all other tables). **Operational Warning:** Executing `20261129102029_F06_AddEmailOutboxMessages.Down()` **permanently loses any pending/unprocessed outbox jobs**; drain or back up pending rows first.

## Evidence & Verification
- `CODE:` `EmailOutboxMessage.cs`, `EmailOutboxMessageConfiguration.cs`, `20261129102029_F06_AddEmailOutboxMessages.cs`, `20261129113438_F06_AddEmailOutboxRetention.cs`, `EmailOutboxOptions.cs`, `SqlEmailCooldownStore.cs`, `AuthService.cs`, `EmailOutboxProcessor.cs`, `EmailOutboxBackgroundService.cs`, `EmailOutboxRetentionProcessor.cs`, `EmailOutboxRetentionBackgroundService.cs`, `ProductHostExtensions.cs`, `DependencyInjection.cs`
- `TEST:` `tests/RetailFlow.Api.IntegrationTests/F06EmailOutboxTests.cs`, `tests/RetailFlow.Api.IntegrationTests/F06EmailOutboxRetentionTests.cs`
- `RELATED:` [ADR-008](./ADR-008-SQL-Backed-Email-Cooldown-and-Atomic-Reservation.md)
