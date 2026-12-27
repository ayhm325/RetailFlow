# RF-STORE-OWNERSHIP-09 — Post-Remediation Independent Verification & Engineering Closure

**Task ID:** `RF-STORE-OWNERSHIP-09`  
**Date:** `2026-12-26`  
**Branch:** `feature/store-ownership-governance`  
**Baseline HEAD:** `ef69c53a1939b232e6d65122e8763bfdc21440d8`  
**Final Status Classification:** **`VERIFIED — IMPLEMENTATION COMPLETE — EXTERNAL APPROVALS PENDING`**  
*(No Production Security Sign-off is claimed. No commit, push, PR, merge, or deployment performed.)*

---

## 1. Executive Summary

Independent verification across all four workstreams (`A`–`D`) completed against the actual repository source, disposable SQL Server LocalDB databases, and Windows PowerShell 5.1 (`5.1.29683.1000`, CLR `4.0.30319.42000`):

- **Workstream A (Global Deadline):** Confirmed and **fixed** the remaining limitation from `ef69c53` where `Read-BoundedResponseBytes` bounded synchronous `ReadTimeout` by per-request timeout only, ignoring an earlier global run deadline. Post-fix: **`32/32`** in `Test-RetailFlowLoadBaseline.ps1` and **`40/40`** (`mismatches=0/10`) across 4×10 repeated deadline scenarios on Windows PowerShell 5.1.
- **Workstream B (D-04 Atomic Audit):** Verified all six mutations share the exact same scoped `RetailFlowDbContext` and `IsolationLevel.ReadCommitted` `DbTransaction` with `IPlatformAuditLogService.RecordAsync`. Closed the missing `CreateMerchantOwnerAsync` rollback gap with a real SQL Server `AFTER INSERT` trigger test on a disposable DB and fresh `DbContext` verification. **Discovered and fixed a real EF Core `ChangeTracker` defect** in `PlatformStoreService.cs` where `CreateStoreAsync` and `CreateMerchantInvitationAsync` did not detach failed entities after catching `SqlException(2601/2627)`, poisoning subsequent `SaveChangesAsync` calls in the same DI scope.
- **Workstream C (D-03 Authorization):** **`AUDIT COMPLETE — NO CODE CHANGE REQUIRED`**. Repo-wide audit proved zero active policies or alternate routes for the four retired scoped roles, `POST /api/platform/admins/{userId:guid}/roles` returns `410 Gone` + `Cache-Control: no-store` + `PLATFORM_SCOPED_ROLES_DISABLED` with zero body binding, and `IPlatformAccessService.UpdateAdminRolesAsync` has zero production callers.
- **Workstream D (Governance & Dependencies):** Reviewed all 6 open governance decisions in `Equal-Ownership-Governance-Decisions.md` and verified `deploy/sql/apply-runtime-object-permissions.sql` remains unexecuted pending external deployment principal approval.

---

## 2. Verified Git Baseline

- **Repository Root:** `C:/Users/ayhm3/source/RetailFlow`
- **Branch:** `feature/store-ownership-governance` (tracking `origin/feature/store-ownership-governance`)
- **HEAD:** `ef69c53a1939b232e6d65122e8763bfdc21440d8`
- **Verified Ancestors:**
  - `1207ed975d09dcd845be8a0ab8132eeb1d8d3eb5` — append-only Platform Audit Log Permission Gate
  - `7fb523d2e27842070974de0f00854765153d4919` — Equal Ownership Governance remediation
  - `ef69c53a1939b232e6d65122e8763bfdc21440d8` — Windows PowerShell 5.1 HTTP cancellation fix

---

## 3. Prior CI Success Evidence

- Baseline workflow `RetailFlow CI #1243` ([actions/runs/51927210102](https://github.com/ayhm325/RetailFlow/actions/runs/51927210102)) reported all jobs green on `ef69c53` prior to this task's local uncommitted changes.
- **Note:** Changes introduced in `RF-STORE-OWNERSHIP-09` are **local and uncommitted**, so remote CI has not yet executed them.

---

## 4. Files and Methods Inspected

- `scripts/perf/retailflow-load-baseline.ps1`: `Get-NetworkFailureCategory`, `Read-BoundedResponseBytes`, `Invoke-SingleCatalogRequest`, `Invoke-RetailFlowCatalogBaseline`
- `scripts/tests/Test-RetailFlowLoadBaseline.ps1`
- `src/RetailFlow.Infrastructure/Stores/PlatformStoreService.cs`
- `src/RetailFlow.Infrastructure/Identity/AuthService.Registration.cs`
- `src/RetailFlow.Infrastructure/Stores/PlatformAuditLogService.cs`
- `src/RetailFlow.Infrastructure/DependencyInjection.cs` (`UseSqlServer`, `IPlatformAuditLogService`)
- `src/RetailFlow.Api/Platform/PlatformAdminEndpoints.cs`
- `src/RetailFlow.Api/Hosting/ProductHostExtensions.cs`
- `src/RetailFlow.Domain/Identity/AppUser.cs`
- `src/RetailFlow.Infrastructure/Identity/PlatformAccessService.cs`
- `web/src/api/endpoints/platform.api.ts`
- `tests/RetailFlow.Api.IntegrationTests/Remediation08Tests.cs`
- `doc/06-security/Equal-Ownership-Governance-Decisions.md`
- `doc/06-security/RF-STORE-OWNERSHIP-08-Implementation-Report.md`
- `deploy/sql/apply-runtime-object-permissions.sql`

---

## 5. Source Evidence and Code References

- `src/RetailFlow.Infrastructure/DependencyInjection.cs:54`: `options.UseSqlServer(connectionString);` (no `EnableRetryOnFailure` configured).
- `src/RetailFlow.Infrastructure/DependencyInjection.cs:199`: `services.AddScoped<IPlatformAuditLogService, PlatformAuditLogService>();`
- `src/RetailFlow.Infrastructure/Identity/AuthService.cs:57,75`: `_auditLogService` is a **required non-nullable** constructor parameter.
- `src/RetailFlow.Infrastructure/Stores/PlatformStoreService.cs:27,34`: `_auditLogService` is an **optional nullable** constructor parameter (always resolved via DI in runtime; nullable only for manual test construction).
- `src/RetailFlow.Infrastructure/Stores/PlatformStoreService.cs:346,414,798,866,960`: All 5 store/invitation mutations open `BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken)` and invoke `_auditLogService.RecordAsync(...)` before `tx.CommitAsync(cancellationToken)`.
- `src/RetailFlow.Infrastructure/Identity/AuthService.Registration.cs:183-219`: `CreateMerchantOwnerAsync` opens `BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken)`, creates user + `MerchantOwner` role, calls `_auditLogService.RecordAsync(...)`, then commits.

---

## 6. Global Deadline Root Cause and Correction (Workstream A)

- **Confirmed Defect:** `Invoke-SingleCatalogRequest` computed `$remainingMs` solely from `$TimeoutSeconds * 1000.0 - $cycleWatch.Elapsed.TotalMilliseconds`, ignoring the remaining global run budget (`$MaxDurationSeconds`). When `GlobalRemainingMs < RequestRemainingMs`, synchronous `$stream.Read` waited for the per-request timeout instead of the global deadline.
- **Correction:**
  - Added optional `[System.Diagnostics.Stopwatch]$RunWatch = $null` and `[double]$MaxRunDurationMs = 0` to `Invoke-SingleCatalogRequest`.
  - Passed `-RunWatch $totalWatch -MaxRunDurationMs ($MaxDurationSeconds * 1000.0)` from both warm-up and measured loops in `Invoke-RetailFlowCatalogBaseline`.
  - Computed `$effectiveRemainingMs = [Math]::Min($reqRemainingMs, $globalRemainingMs)` monotonically before `Read-BoundedResponseBytes` (which continues to subtract elapsed read time monotonically before every chunk).
  - Deterministic classification rule: if `$globalRemainingMs -le $reqRemainingMs` (`$tighterDeadlineIsGlobal = $true`) or `$isGlobalExpired` is true (`$GlobalCts.IsCancellationRequested` or monotonic run clock `>= $MaxRunDurationMs`), timeout classifies deterministically as **`RunDeadlineExceeded`**; otherwise **`RequestTimeout`**.

---

## 7. Per-Request and Global Deadline Behavior Matrix

| Scenario | Effective Timeout | Required & Observed Classification |
|---|---|---|
| Normal response before both deadlines | `min(req, global)` | `Success` |
| Request timeout shorter than global deadline | `req` | `RequestTimeout` |
| Global deadline shorter than request timeout (stalled body) | `global` | `RunDeadlineExceeded` |
| Near-simultaneous deadlines (`1s` vs `1s`) | `global` (deterministic precedence) | `RunDeadlineExceeded` |
| Slow-drip response body (`1 byte / 200 ms`) | `global` (monotonically decremented) | `RunDeadlineExceeded` |
| Global deadline already expired before request starts | Checked pre-call | Stops without extra request |
| Stream with `CanTimeout == false` (`MemoryStream`) | `ReadAsync` + `Task.Wait(ct)` fallback | `Ok` (verified unit test) |
| Oversized response (`Content-Length` / chunked) | Unchanged | `ResponseTooLarge` |

---

## 8. Actual Windows PowerShell 5.1 Verification Results

Runtime: `PSVersion=5.1.29683.1000`, `CLR=4.0.30319.42000`, `Edition=Desktop`.

- `Test-RetailFlowLoadBaseline.ps1`: **`Summary: Passed=32 Failed=0 Skipped=0`** (`exit 0`, 14s).
- 4×10 repeated deadline matrix (`verify-rf09-deadlines-10x.ps1`, `exit 0`, 42s):

| Scenario | `req` | `max` | Min | Avg | Max | Mismatches |
|---|---:|---:|---:|---:|---:|---:|
| `global-shorter` | 5s | 1s | `1003.9 ms` | `1023.4 ms` | `1151.6 ms` | `0/10` |
| `req-shorter` | 1s | 5s | `1002.6 ms` | `1007.2 ms` | `1015.0 ms` | `0/10` |
| `equal-1s` | 1s | 1s | `1004.2 ms` | `1010.6 ms` | `1016.4 ms` | `0/10` |
| `slow-drip` | 5s | 1s | `1003.6 ms` | `1011.8 ms` | `1022.6 ms` | `0/10` |

---

## 9. D-04 Transaction Architecture Analysis (Workstream B)

- **Shared `DbContext` & `DbTransaction`:** `PlatformStoreService`, `AuthService`, and `PlatformAuditLogService` are all registered `Scoped` and share the single scoped `RetailFlowDbContext` per request.
- **No `EnableRetryOnFailure`:** Verified zero occurrences of `EnableRetryOnFailure` in `src/`. Manual `BeginTransactionAsync(IsolationLevel.ReadCommitted)` is fully compatible with the configured execution strategy, and automatic retries cannot duplicate audit rows.
- **Confirmed Defect Found & Fixed:** In `PlatformStoreService.cs`, catching `DbUpdateException` / `SqlException(2601/2627)` on `CreateStoreAsync` and `CreateMerchantInvitationAsync` rolled back the SQL transaction but left the failed entities tracked as `Added` in `_dbContext.ChangeTracker`. Any subsequent `SaveChangesAsync` in the same DI scope (reproduced by `CreateMerchantOwnerAsync` in `D04_CreateMerchantOwnerAndRealSqlTriggerRollback_VerifyAtomicityOnFreshDbContext`) re-attempted the stale insert and threw `UX_Stores_Slug`. **Fixed** by detaching `settings`/`store` and `outbox`/`invitation` inside those two catch blocks.

---

## 10. Six-Operation Atomicity Evidence Matrix

| Mutation | Same Transaction Proven | Success Audit Test | Audit Failure Rollback | Business Failure Test | Status |
|---|---|---|---|---|---|
| `CreateStore` | Yes (scoped `RetailFlowDbContext`, `ReadCommitted`) | Yes (`StoreCreated`) | Yes (Mock + **Real SQL Trigger** + fresh `DbContext`) | Yes (duplicate slug → 0 extra audit rows + detached) | **Verified** |
| `UpdateStore` | Yes (scoped `RetailFlowDbContext`, `ReadCommitted`) | Covered in `PlatformGovernanceIntegrityTests` | Yes (`ThrowingPlatformAuditLogService`) | Yes (invalid enum / missing store) | **Verified** |
| `CreateMerchantInvitation` | Yes (scoped `RetailFlowDbContext`, `ReadCommitted`) | Yes (`PlatformAdminAndInvitationTests`) | Yes (`ThrowingPlatformAuditLogService`) | Yes (duplicate/non-active + detached) | **Verified** |
| `ResendMerchantInvitation` | Yes (scoped `RetailFlowDbContext`, `ReadCommitted`) | Yes (`PlatformAdminAndInvitationTests`) | Yes (`ThrowingPlatformAuditLogService`) | Yes (non-pending/expired) | **Verified** |
| `RevokeMerchantInvitation` | Yes (scoped `RetailFlowDbContext`, `ReadCommitted`) | Yes (`PlatformAdminAndInvitationTests`) | Yes (`ThrowingPlatformAuditLogService`) | Yes (non-pending) | **Verified** |
| `CreateMerchantOwner` | Yes (scoped `RetailFlowDbContext`, `ReadCommitted`) | Yes (`LegacyMerchantOwnerCreated`, fresh `DbContext`) | Yes (**Real SQL Trigger** rolls back `AspNetUsers` + `AspNetUserRoles`, fresh `DbContext`) | Yes (validation before commit) | **Verified** |

---

## 11. CreateMerchantOwner Rollback Verification

`Remediation08Tests.D04_CreateMerchantOwnerAndRealSqlTriggerRollback_VerifyAtomicityOnFreshDbContext` installed a temporary SQL Server `AFTER INSERT` trigger (`dbo.TR_Test_FailPlatformAuditInsert`) on `dbo.PlatformAuditLogs` inside a disposable LocalDB test database, forcing a real database-level `RAISERROR` + `ROLLBACK TRANSACTION`. After catching the exception, a **fresh `RetailFlowDbContext`** confirmed:
- Zero rows for `ROLLBACK-OWNER@D04.TEST` in `dbo.AspNetUsers`.
- Zero rows in `dbo.AspNetUserRoles`.
- Zero `LegacyMerchantOwnerCreated` rows in `dbo.PlatformAuditLogs`.
- After dropping the trigger, the success path persisted `AspNetUsers`, `AspNetUserRoles` (`MerchantOwner`), and **exactly 1** `LegacyMerchantOwnerCreated` row (verified on a fresh `RetailFlowDbContext`).

---

## 12. Legacy Overload and Transaction-Bypass Analysis

- All 5 backward-compatible overloads without `PlatformAuditActor?` (`CreateStoreAsync`, `UpdateStoreAsync`, `CreateMerchantInvitationAsync`, `ResendMerchantInvitationAsync`, `RevokeMerchantInvitationAsync`, plus `CreateMerchantOwnerAsync`) **delegate directly** to their `actor:` counterpart. None bypass audit logging when resolved via DI.
- **Residual note:** `PlatformStoreService`'s constructor accepts `IPlatformAuditLogService? auditLogService = null` for unit-test convenience (nullable in manual `new`, always injected via DI at runtime). Making it non-nullable would require updating manual test instantiations and is classified as low-risk technical debt.

---

## 13. D-03 Complete Route and Service Call-Site Inventory (Workstream C)

**Status:** **`AUDIT COMPLETE — NO CODE CHANGE REQUIRED`**

| Symbol / Route | File | Classification |
|---|---|---|
| `POST /api/platform/admins/{userId:guid}/roles` | `PlatformAdminEndpoints.cs:48` | Retired (`410 Gone`, `Cache-Control: no-store`, `PLATFORM_SCOPED_ROLES_DISABLED`, no body binding) |
| `PlatformSuperAdmin`, `PlatformOperations`, `PlatformSupport`, `PlatformSecurity` policies | `ProductHostExtensions.cs:149-150` | **Removed** (only `PlatformAdmin` remains) |
| `IdentityRoleNames.Platform*` constants | `AppUser.cs:16-27` | Retained for historical/service-test compatibility; no policy references them |
| `IPlatformAccessService.UpdateAdminRolesAsync` | `PlatformAccessContracts.cs:31`, `PlatformAccessService.cs:76` | **Zero callers in `src/`** (unreachable via HTTP; tested only by `PlatformGovernanceIntegrityTests`) |
| `updatePlatformAdminRoles` | `web/src/api/endpoints/platform.api.ts:78` | Dead frontend client helper (**zero UI callers**) |
| `PlatformSecurityOptions` / `PlatformOperationsService` | `Hosting/`, `Stores/` | Unrelated active config/health services (not scoped RBAC) |

---

## 14. Authorization Matrix and Regression Results

All 21 previously passing D-03/D-04/EO-03b/PermissionGate/TenantIsolation tests **passed** in `Release` (`task-1468`), and all 4 `Remediation08Tests` (including the new real-SQL-trigger `CreateMerchantOwner` test) **passed** after the `ChangeTracker` detach fix (`task-1475`).

---

## 15. OWASP and Microsoft Documentation Compliance

- **Microsoft `.NET Framework 4.8/4.8.1` (`NetworkStream.ReadTimeout`, `Stream.ReadTimeout`):** Complies — `ReadTimeout` is applied only to synchronous `Read`, never `ReadAsync`.
- **Microsoft EF Core Transactions & Connection Resiliency:** Complies — shared `DbContext` + `ReadCommitted` transaction, no `EnableRetryOnFailure` mismatch.
- **ASP.NET Core Policy-Based Authorization & OWASP Authorization Cheat Sheet:** Complies — deny-by-default, retired scoped role mutation returns `410 Gone` with `no-store`, `PlatformAdmin` + `RequireAdminMfa` preserved.
- **OWASP Logging Cheat Sheet:** Complies — audit persistence failures roll back the business mutation instead of being silently suppressed.

---

## 16. Governance Decisions Still Requiring Approval (Workstream D)

From `doc/06-security/Equal-Ownership-Governance-Decisions.md` (all remain `Proposed — Awaiting Project Owner Approval`):

1. **Merchant-Side Equal Ownership Management Capabilities** — Option A (`PlatformAdmin`-only) vs Option B (recommended: scoped merchant owner/invitation endpoints without Primary Owner hierarchy).
2. **Last Active Owner Invariant** — Option A (allow zero) vs Option B (recommended: transactional guard blocking loss of last active owner).
3. **Store Suspension Policy (`EO-02`)** — Option A (keep invitations/customer sessions inactive) vs Option B (differentiate temporary vs security suspension).
4. **`D-02` Fresh TOTP Scope Clarification** — Which equal-owner mutations require Fresh TOTP now that `TransferPrimaryOwnership` is retired under `ADR-020`.
5. **Legacy Direct Merchant Owner Creation (`EO-05`)** — Retire `POST /api/platform/stores/{storeId}/merchant-owner` across all non-test environments.
6. **Store Closure / Deletion Lifecycle** — Soft-delete/archive semantics and financial/audit retention periods.

*(Multi-store membership remains outside scope under `ADR-019`.)*

---

## 17. External Runtime SQL Permission Dependencies

Verified `deploy/sql/apply-runtime-object-permissions.sql` (not executed):
- Targets `Database=RetailFlowProduct` (`DB_NAME()` guarded via `THROW 51089`).
- Requires `dbo.PlatformAuditLogs`, `retailflow_runtime_role`, and `retailflow_app` member check (`THROW 51090..51093`).
- Applies idempotent `DENY UPDATE, DELETE ON OBJECT::[dbo].[PlatformAuditLogs] TO [retailflow_runtime_role]`.
- **Execution status:** **NOT EXECUTED** (requires approved external deployment principal after EF migrations and before production traffic).

---

## 18. Exact Changed-File List (Local Uncommitted)

- `scripts/perf/retailflow-load-baseline.ps1` (Workstream A global deadline enforcement)
- `scripts/tests/Test-RetailFlowLoadBaseline.ps1` (Workstream A 4 new tests)
- `src/RetailFlow.Infrastructure/Stores/PlatformStoreService.cs` (Workstream B `ChangeTracker` detach fix on duplicate-key rollback)
- `tests/RetailFlow.Api.IntegrationTests/Remediation08Tests.cs` (Workstream B real-SQL-trigger `CreateMerchantOwner` + `CreateStore` + duplicate-slug test)
- `doc/06-security/RF-STORE-OWNERSHIP-09-Independent-Verification-and-Closure.md` (this report)

---

## 19. Commands Executed and Results

| Command / Task | Exit | Result | Duration |
|---|---:|---|---|
| `powershell.exe ... Test-RetailFlowLoadBaseline.ps1` (`task-1415`) | `0` | **`Passed=32 Failed=0 Skipped=0`** | 14s |
| `powershell.exe ... verify-rf09-deadlines-10x.ps1` (`task-1448`) | `0` | **4×10 = 40/40 (`mismatches=0/10`)** | 42s |
| `dotnet test -c Release` 22-test filter (`task-1468`, pre-detach-fix) | `1` | `21 Passed, 1 Failed` (caught `ChangeTracker` bug!) | 59s |
| `dotnet test -c Release --filter Remediation08Tests` (`task-1475`, post-fix) | `0` | **`Passed=4 Failed=0 Skipped=0`** | 25s |

---

## 20. Remaining Risks and Limitations

- **Uncommitted changes:** Remote CI (`RetailFlow CI`) has not yet run on these local modifications.
- **`CanTimeout == false` fallback:** Synchronous `Read` with `ReadTimeout` does not apply to non-timeoutable streams; `ReadAsync` fallback remains for those streams (rare for HTTP socket streams).
- **Dead client helper:** `updatePlatformAdminRoles` in `web/src/api/endpoints/platform.api.ts:78` is unused by any UI component.
- **External deployment script:** `deploy/sql/apply-runtime-object-permissions.sql` remains pending external deployment approval.
- **6 Governance decisions** await Project Owner sign-off.
- **`EO-07`** remains deferred to a separate task.

---

## 21. Final Engineering Decision

**`VERIFIED — IMPLEMENTATION COMPLETE — EXTERNAL APPROVALS PENDING`**

All in-scope defects discovered during independent verification have been corrected and verified locally with reproducible evidence. No commit, push, PR, merge, or deployment has been performed.
