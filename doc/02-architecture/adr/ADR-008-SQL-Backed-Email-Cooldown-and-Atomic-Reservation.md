# ADR-008: SQL-Backed Email Cooldown and Atomic Recipient Reservation

**Status:** Owner Decision Implemented — Pending Final Sign-off  
**Date:** 2026-11-29  
**Owner / Approver:** Project Owner (WP-SEC01-C)

## Context
`SEC-01` identified email-sending authentication flows (`RequestPasswordResetAsync` and `RequestEmailConfirmationAsync`) as vulnerable to per-IP bypasses (e.g., distributed IPs or multiple instances) and concurrent race conditions when using only in-memory per-IP rate limiting (`ProductHostExtensions.cs`). Multiple user accounts across different stores (`StoreId`/`StoreSlug`) or platform scopes can also share the same normalized email address, allowing recipient-mailbox flooding or bypassing per-account cooldowns.

## Decision Drivers
- Durable, multi-instance-safe cooldown across restarts and horizontal scale without introducing Redis or external cache dependencies in Commercial MVP.
- Dual-bucket enforcement: independent per-account (`UserId + EmailPurpose`) and per-recipient (`NormalizedEmail + EmailPurpose`, cross-store/cross-platform) cooldowns, defaulting to `60` seconds each.
- Single authoritative UTC clock (`SQL Server SYSUTCDATETIME()` as `datetimeoffset(3)`) so application clock skew cannot bypass or extend cooldowns.
- Atomicity under concurrency: neither bucket may be committed if the other is active or fails.
- Privacy and zero plaintext PII/key exposure in database tables and structured audit logs.
- Fail-closed behavior on SMTP failure (cooldown remains consumed) and on SQL lock acquisition failure (`InfrastructureFailure` suppresses email send while preserving generic `202 Accepted` API responses).

## Options Considered
1. **In-Memory `IMemoryCache` / Per-IP Rate Limiter Only:** Simple, zero schema change, but lost on restart, bypassable across instances/IPs, and cannot coordinate per-recipient across stores atomically. Rejected.
2. **External Redis / Distributed Cache:** Fast, but adds a new infrastructure dependency not in the approved SQL Server + EF Core stack (`ADR-002`). Rejected for MVP.
3. **SQL Server `EmailCooldownReservations` + Deterministic `sys.sp_getapplock` + HMAC-SHA256 Fingerprints + SQL `SYSUTCDATETIME()`:** Uses existing SQL Server persistence (`ADR-002`), deterministic lock ordering within a single `ReadCommitted` transaction to prevent deadlocks and partial commits, SQL Server UTC clock authority, and keyed HMAC-SHA256 32-byte hashes (`EmailCooldown:FingerprintKeyBase64`, 64-byte secret) to avoid storing plaintext emails. Selected.

## Decision
1. Add a dedicated SQL Server table `dbo.EmailCooldownReservations` with composite PK `(Scope, Purpose, KeyHash)` (`Scope`: `Account=1`, `Recipient=2`; `Purpose`: `PasswordReset=1`, `EmailConfirmation=2`; `KeyHash`: `binary(32)`), `NextAllowedAtUtc` (`datetimeoffset(3)`), and cleanup index `IX_EmailCooldownReservations_NextAllowedAtUtc`. Do not add cooldown columns to `AspNetUsers` and do not store `LastReservedAtUtc` or retain expired fingerprints.
2. Compute `KeyHash` via HMAC-SHA256 using `EmailCooldown:FingerprintKeyBase64` (64 cryptographically random bytes encoded as Base64 per .NET `HMACSHA256` key-size guidance; mandatory outside `Development` via `ValidateOnStart()`; 64-byte deterministic `Development`-only fallback with startup warning) and domain-separated inputs:
   - `RetailFlow.EmailCooldown.v1|account|{UserId:N}`
   - `RetailFlow.EmailCooldown.v1|recipient|{NormalizedEmail}`
3. Enforce atomic dual-bucket reservation in `SqlEmailCooldownStore.TryReserveAsync` inside one `ReadCommitted` transaction by:
   - Acquiring transaction-scoped `sys.sp_getapplock` (`Exclusive`, `Transaction`, `public`, fixed internal constant `ApplicationLockTimeoutMilliseconds = 1000`) in deterministic ordinal order of lock resource names, explicitly rolling back on any negative return code (`< 0`, including `-3` deadlock) without dispatching email.
   - Capturing one authoritative SQL Server UTC timestamp (`SELECT CAST(TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00') AS datetimeoffset(3))`) inside the transaction and reusing it for both Account and Recipient comparisons and `NextAllowedAtUtc` (`60` seconds default per bucket).
   - Treating expired rows (`NextAllowedAtUtc <= sqlUtcNow`) as immediately reusable even before physical cleanup.
4. Integrate `IEmailCooldownStore.TryReserveAsync` in `AuthService.RequestPasswordResetAsync` and `AuthService.RequestEmailConfirmationAsync` prior to Identity token generation and `IRetailFlowEmailSender` invocation, preserving generic `202 Accepted` HTTP responses, fail-closed SMTP retention, and sanitized persistence error logging: `SqlEmailCooldownStore.ReserveBucketAsync` inserts new rows via a parameterized `DbCommand` on the active `DbConnection`/`DbTransaction` (avoiding EF Core `SaveChangesFailed` / `CommandError` exception logging), and `SqlEmailCooldownStore` never passes raw `Exception` objects or `ex.Message` to `ILogger`, emitting only `Purpose`, `UserId`, `ReasonCode`, `SqlErrorNumber`, `ExceptionType`, and `TraceId`.
5. Enforce RetailFlow configuration guardrails via `ValidateOnStart()` and explicit `ArgumentOutOfRangeException` checks in `MaintenanceBackgroundService.DeleteExpiredEmailCooldownReservationsAsync` without silent clamping (`Math.Max`/`Math.Clamp`): `PerAccountSeconds` and `PerRecipientSeconds` in `1..1800` (tied to the 30-minute Identity email token lifetime in `DependencyInjection.cs`), `CleanupBatchSize` in `1..500`, and `MaxCleanupBatchesPerSweep` in `1..10`.
6. Perform bounded background cleanup of expired rows (`NextAllowedAtUtc <= CAST(TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00') AS datetimeoffset(3))`) in `MaintenanceBackgroundService` (`CleanupBatchSize = 500`, `MaxCleanupBatchesPerSweep = 10`).

## Coordinated Key Rotation
1. Stop accepting eligible email-reservation operations across all instances.
2. Drain in-flight operations.
3. Ensure existing cooldowns have expired.
4. Run cleanup and verify `dbo.EmailCooldownReservations` is empty.
5. Deploy the same new 64-byte Base64 `EmailCooldown:FingerprintKeyBase64` key to all instances.
6. Verify configuration consistency.
7. Resume email operations.

## Consequences & Risks
- **Positive:** Prevents email flooding and concurrent duplicate sends across instances, stores, restarts, and skewed app clocks without external infrastructure; protects user privacy via keyed HMAC-SHA256 fingerprints without unnecessary retention.
- **Negative / Operational:** Requires `EmailCooldown:FingerprintKeyBase64` (64-byte Base64 secret) to be provisioned consistently across all non-Development instances (validated on startup).
- **Migration / Rollback:** Additive migration `20261129083303_SEC01_AddEmailCooldownReservations` creates only `dbo.EmailCooldownReservations`; `Down()` drops the table cleanly without touching `AspNetUsers` or other tables.
- **Scope Note:** `WP-SEC01-C` addresses outbound email cooldowns (`RequestPasswordResetAsync` and `RequestEmailConfirmationAsync`) and does not close broader `SEC-01` items (e.g., per-account login throttling, refresh/MFA rate limits, or `F-06` timing discrepancy).

## Evidence & Verification
- `CODE:` `src/RetailFlow.Infrastructure/Persistence/EmailCooldownReservation.cs`, `src/RetailFlow.Infrastructure/Persistence/Configurations/EmailCooldownReservationConfiguration.cs`, `src/RetailFlow.Infrastructure/Persistence/Migrations/20261129083303_SEC01_AddEmailCooldownReservations.cs`, `src/RetailFlow.Infrastructure/Identity/EmailCooldownOptions.cs`, `src/RetailFlow.Infrastructure/Identity/EmailCooldownFingerprintService.cs`, `src/RetailFlow.Infrastructure/Identity/SqlEmailCooldownStore.cs`, `src/RetailFlow.Infrastructure/Identity/AuthService.cs`, `src/RetailFlow.Infrastructure/DependencyInjection.cs`, `src/RetailFlow.Api/Hosting/MaintenanceBackgroundService.cs`
- `TEST:` `tests/RetailFlow.Api.IntegrationTests/EmailCooldownProtectionTests.cs` (SQL Server integration & options suite)
- `STANDARD:` OWASP Forgot Password Cheat Sheet; Supabase Auth (`60s`) & Clerk (`30s`) industry baselines; Microsoft .NET `HMACSHA256` (64-byte key recommendation); Microsoft SQL Server `sys.sp_getapplock` & `SYSUTCDATETIME()`.
