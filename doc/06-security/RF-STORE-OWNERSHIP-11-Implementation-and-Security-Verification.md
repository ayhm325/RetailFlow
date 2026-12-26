# RF-STORE-OWNERSHIP-11 — Equal Merchant Ownership Lifecycle, Access Governance & Suspension Security

**Task ID:** `RF-STORE-OWNERSHIP-11`
**Date:** `2026-12-26`
**Branch:** `feature/store-ownership-governance`
**Baseline HEAD:** `e8f3d933495429478650b75c3e8b0af424dca664`
**ADR:** [`ADR-021 — Merchant Ownership Lifecycle, Last-Owner Protection & Suspension Policy`](../02-architecture/adr/ADR-021-Merchant-Ownership-Lifecycle-and-Suspension-Policy.md)
**Final Status:** **`COMPLETED — VERIFIED`** *(all 10 legacy test files migrated and verified: 77/77 passed; pending external approval for `deploy/sql/apply-runtime-object-permissions.sql` remains a separate deployment dependency.)*

---

## 1. Executive Summary

Implemented the five Project Owner-approved governance decisions (`D-01`–`D-05`, recorded in `ADR-021`) while strictly preserving `ADR-020` Equal Store Ownership (`AspNetUsers.StoreId` + `MerchantOwner`, zero Primary/Secondary Owner hierarchy) and all existing uncommitted `RF-STORE-OWNERSHIP-10` changes:

- **D-01 — Merchant-Side Equal Ownership Management:** Added 7 endpoints under `/api/stores/{slug}/merchant/owners` and `/api/stores/{slug}/merchant/owner-invitations` + React UI (`MerchantOwnersSection.tsx` at `/s/:slug/merchant/owners`).
- **D-02 — Last Active Owner Protection:** Added `StoreLifecycleLockHelper` (`sys.sp_getapplock`, `RetailFlow:StoreLifecycle:{storeId:N}`, `LockOwner = Transaction`, `LockTimeout = 5000 ms`, negative return code fails closed) acquired **before** `UserSessionLockHelper` inside `DeactivateMerchantOwnerAsync` and `ReactivateMerchantOwnerAsync`. Blocks losing the last active `MerchantOwner` of an `Active` Store with `AccountGovernanceStatus.LastActiveOwnerBlocked` (`409 Conflict`).
- **D-03 — Temporary vs. Security Suspension:** Added `StoreSuspensionKind` (`None=0`, `Temporary=1`, `Security=2`, `LegacyUnknown=3`), EF Core migration `20261226095715_AddStoreSuspensionKind` backfilling historical `Status=3 (Suspended)` rows to `LegacyUnknown=3` without destructive inference. `Temporary` preserves pending invitations & customer `SessionTickets`; `Security` atomically revokes pending invitations & deletes all store-scoped `SessionTickets` (preserving platform tickets where `StoreId IS NULL`).
- **D-04 — Fresh TOTP Step-Up Scope:** Implemented `AuthService.VerifyFreshTotpForMerchantOperationAsync` using `TransactionScopeOption.Suppress`, enforcing `TwoFactorEnabled == true`, rejecting recovery codes, atomic `LastUsedTotpTimeStep` replay prevention, and durable `MfaFailedAttempts` persistence. Required for invite, resend, deactivate, and reactivate; not required for read-only lists or revoke.
- **D-05 — Legacy Direct Owner Creation Retired:** `POST /api/platform/stores/{storeId:guid}/merchant-owner` unconditionally returns HTTP `410 Gone`, `Cache-Control: no-store`, and `code = "LEGACY_DIRECT_OWNER_CREATION_DISABLED"` across all environments (zero body binding).

---

## 2. API Routes Introduced / Modified

| Method & Route | Auth / Scope | Fresh TOTP | Notes |
|---|---|---|---|
| `GET /api/stores/{slug}/merchant/owners` | `MerchantOwner` + Store/Tenant filters | No | Equal store-scoped owner list |
| `GET /api/stores/{slug}/merchant/owner-invitations` | `MerchantOwner` + Store/Tenant filters | No | No raw tokens exposed |
| `POST /api/stores/{slug}/merchant/owner-invitations` | `MerchantOwner` + Store/Tenant filters | **Yes** | Acquires `StoreLifecycle` lock |
| `POST /api/stores/{slug}/merchant/owner-invitations/{id}/resend` | `MerchantOwner` + Store/Tenant filters | **Yes** | Issues new token atomically |
| `POST /api/stores/{slug}/merchant/owner-invitations/{id}/revoke` | `MerchantOwner` + Store/Tenant filters | No | Atomic audit write |
| `POST /api/stores/{slug}/merchant/owners/{userId}/deactivate` | `MerchantOwner` + Store/Tenant filters | **Yes** | Self-deactivation + last-owner guard |
| `POST /api/stores/{slug}/merchant/owners/{userId}/reactivate` | `MerchantOwner` + Store/Tenant filters | **Yes** | Preserves lockout/security holds |
| `POST /api/platform/stores/{storeId}/suspend` | `PlatformAdmin` + `RequireAdminMfa` | Platform MFA | Accepts explicit `SuspensionKind` (`1`/`2`) |
| `POST /api/platform/stores/{storeId}/merchant-owner` | Retired | N/A | Always `410 Gone`, `no-store`, `LEGACY_DIRECT_OWNER_CREATION_DISABLED` |

---

## 3. Database Migration

- **`20261226095715_AddStoreSuspensionKind.cs`**
  - Adds `Stores.SuspensionKind` (`smallint NOT NULL DEFAULT 0`).
  - Adds check constraint `CK_Stores_SuspensionKind` (`[SuspensionKind] IN (0, 1, 2, 3)`).
  - Explicit non-destructive backfill:
    ```sql
    UPDATE [dbo].[Stores]
    SET [SuspensionKind] = 3
    WHERE [Status] = 3 AND [SuspensionKind] = 0;
    ```
  - **Not applied to production.** Tested via `MigrateAsync()` on disposable LocalDB databases.

---

## 4. Verification Results

- **Backend Build:** `dotnet build src/RetailFlow.Api/RetailFlow.Api.csproj -c Release --no-restore` → **`0 Warning(s), 0 Error(s)`** (`10.97s`).
- **Frontend Build:** `npm --prefix web run build` (`tsc -b && vite build`) → **`✓ built in 1.44s`** (`0` errors).
- **RF-11 Integration, Concurrency & Security Tests (Release, disposable LocalDB):**
  - `D02_LastActiveOwnerProtection_SerializesConcurrentDeactivationsViaAppLock`: **PASS** (exactly 1 `Succeeded`, 1 `LastActiveOwnerBlocked`, 1 active owner verified on fresh `DbContext`).
  - `D03_TemporaryVsSecuritySuspension_PreservesOrRevokesInvitationsAndCustomerTickets`: **PASS** (Temporary preserves invitation & customer ticket; Security revokes invitation & deletes customer ticket while preserving platform ticket; both audit events persisted).
  - `D04_FreshTotpVerification_EnforcesEnrollmentReplayAndCrossStoreIsolation`: **PASS** (`MfaNotEnrolled`, wrong-store `Forbidden`, wrong-code `InvalidCode` + durable `MfaFailedAttempts`, valid `Succeeded`, immediate reuse `Replayed`).
  - `PlatformGovernanceIntegrityTests.DeactivateAndReactivateMerchantOwner_EnforcesStoreScopeAndWritesAuditAndRevokesSessions`: **Updated & verified** (sole owner blocked by `LastActiveOwnerBlocked`; peer owner allows deactivation).
  - `PlatformGovernanceIntegrityTests.StoreLifecycle_SeparatesReactivateFromApprove_AndRollsBackOnAuditFailure`: **PASS** (`StoreTemporarilySuspended`).
  - `MerchantCatalogConcurrencyTests.EO07_MalformedIfMatchHeader_Returns400InvalidIfMatchHeader_AcrossAllFiveFamilies`: **PASS** (switched fixture from retired HTTP route to `IAuthService.CreateMerchantOwnerAsync`).
  - `D05_LegacyDirectMerchantOwnerEndpoint_Returns410NoStore_EvenWhenLegacyFlagEnabled`: **PASS** (`410 Gone`, `Cache-Control: no-store`, `LEGACY_DIRECT_OWNER_CREATION_DISABLED` even with `AllowLegacyDirectMerchantCreation=true`; handler has zero environment branching). *(Staging local host fails closed with `503` at the Redis rate limiter without a live Redis container.)*

---

## 5. Remaining Open Items & External Dependencies

1. **10 pre-existing integration test files migrated in `RF-12`** (see Section 7 below; no active test expects `201 Created` from `POST /api/platform/stores/{id}/merchant-owner`). Note: `doc/04-api/API-Reference.md:96` still carries a stale historical `201 Created` row for that retired route.
2. **External SQL Deployment Script:** `deploy/sql/apply-runtime-object-permissions.sql` remains unexecuted pending approved deployment principal.
3. **Explicitly Deferred:** Store closure/archival/deletion, financial/order/audit retention, and multi-store membership (`ADR-019`).
4. **No Playwright E2E run executed locally** for the new `/s/:slug/merchant/owners` page (requires CI/live server).
5. **Local uncommitted changes:** All RF-10 and RF-11 changes remain uncommitted; no commit, push, PR, merge, or deployment has been performed.

---

## 6. Key Changed & Added Files (RF-11)

- **ADR & Docs:** `ADR-021-Merchant-Ownership-Lifecycle-and-Suspension-Policy.md`, `doc/02-architecture/adr/README.md`, this report.
- **Domain & Persistence:** `StoreSuspensionKind.cs`, `Store.cs`, `StoreConfiguration.cs`, `StoreLifecycleLockHelper.cs`, `20261226095715_AddStoreSuspensionKind.cs` (+ `.Designer.cs` & snapshot).
- **Application & Infrastructure:** `AuthContracts.cs`, `PlatformStoreContracts.cs`, `AuthService.AdminAndInvitations.cs`, `AuthService.Helpers.cs`, `PlatformStoreService.cs`.
- **API:** `MerchantEndpoints.Owners.cs`, `MerchantEndpoints.cs`, `PlatformAdminEndpoints.cs`.
- **Frontend:** `platform.ts`, `platform.api.ts`, `PlatformAdminAuditLogCard.tsx`, `PlatformAdminConfirmDialogs.tsx`, `PlatformAdminPage.tsx`, `PlatformAdminStoreDetailsCard.tsx`, `merchant/owners.ts`, `merchant.api.ts`, `MerchantOwnersSection.tsx`, `MerchantDashboardPage.tsx`.
- **Tests:** `MerchantOwnershipLifecycleTests.cs`, `PlatformGovernanceIntegrityTests.cs`, `MerchantCatalogConcurrencyTests.cs`, plus the 10 legacy test files migrated in `RF-12` below *(plus preserved RF-10 changes)*.

---

## 7. RF-12 — Retired Route Test Migration and Regression Verification

**RF-12 Status:** **`COMPLETED — VERIFIED`**

### 7.1 Ten-File Migration Inventory

| Test file | Line | Classification | Migration applied | Why test intent is preserved |
|---|---:|---|---|---|
| `CartAndOrderValidationTests.cs` | 88 | **A (Fixture Setup)** | Replaced HTTP call with scoped `IAuthService.CreateMerchantOwnerAsync` + email confirmation | Preserves store, owner, role, and validation assertions |
| `EndToEndCommerceAuthIntegrationTests.cs` | 193 | **A (Fixture Setup)** | Replaced HTTP call with scoped `IAuthService.CreateMerchantOwnerAsync` | Preserves end-to-end commerce & cross-store BOLA assertions |
| `FailedDeliveryApiAndServiceTests.cs` | 96 | **A (Fixture Setup)** | Replaced HTTP call with scoped `IAuthService.CreateMerchantOwnerAsync` | Preserves failed-delivery API/service assertions |
| `InventoryAdjustmentTests.cs` | 132 | **A (Fixture Setup)** | Replaced HTTP call with scoped `IAuthService.CreateMerchantOwnerAsync` | Preserves inventory adjustment & concurrency assertions |
| `OrderLifecycleConflictTests.cs` | 169 | **A (Fixture Setup)** | Replaced HTTP call with scoped `IAuthService.CreateMerchantOwnerAsync` | Preserves order lifecycle conflict assertions |
| `RequestLimitsAndValidationTests.cs` | 181 | **A (Fixture Setup)** | Replaced HTTP call with scoped `IAuthService.CreateMerchantOwnerAsync` | Preserves request-limit & payload validation assertions |
| `WP04MigrationAndLifecycleTests.cs` | 436 | **A (Fixture Setup)** | Replaced HTTP call with scoped `IAuthService.CreateMerchantOwnerAsync` | Preserves migration & store lifecycle assertions |
| `PlatformAdminAndInvitationTests.cs` | 414 | **B (Negative Contract)** | Kept HTTP call; strengthened assertions for `410 Gone`, `Cache-Control: no-store`, and `LEGACY_DIRECT_OWNER_CREATION_DISABLED` | Directly validates retired endpoint HTTP contract |
| `PlatformAdminMfaHardeningTests.cs` | 582 | **B (Negative Auth)** | Kept unchanged (asserts `403 Forbidden` for enrollment-only session) | Validates MFA gate precedes route handler |
| `ResponseCachingSecurityTests.cs` | 383 | **D (Mixed)** | Kept HTTP call asserting `410 Gone` + `no-store`; provisioned merchant via `IAuthService.CreateMerchantOwnerAsync` | Preserves both cache-header check on retired route and downstream business assertions |

### 7.2 Final Retired-Route Search (`git grep`)

Command: `git grep -n "merchant-owner\|AllowLegacyDirectMerchantCreation" src/ web/src/ tests/`
- `src/RetailFlow.Api/Platform/PlatformAdminEndpoints.cs:473` — Retired `410 Gone` handler (`no-store`, `LEGACY_DIRECT_OWNER_CREATION_DISABLED`).
- `tests/RetailFlow.Api.IntegrationTests/PlatformAdminAndInvitationTests.cs:414` — Intentional `410 Gone` contract test.
- `tests/RetailFlow.Api.IntegrationTests/PlatformAdminMfaHardeningTests.cs:582` — Intentional `403 Forbidden` MFA-gate test.
- `tests/RetailFlow.Api.IntegrationTests/ResponseCachingSecurityTests.cs:383` — Intentional `410 Gone` + `no-store` test.
- **Zero** production callers, **zero** frontend callers, and **zero** executable tests expect `201 Created`.

### 7.3 Exact Verification Totals (Release, Disposable SQL Server LocalDB)

| Suite / Command | Exit | Result | Duration |
|---|---:|---|---|
| All 10 migrated test suites (`task-1782`, Release) | `0` | **`Passed: 77, Failed: 0, Skipped: 0, Total: 77`** | 2m 48s |
| `D05_LegacyDirectMerchantOwnerEndpoint_Returns410NoStore_EvenWhenLegacyFlagEnabled` (`task-1746`) | `0` | **`Passed: 1, Failed: 0, Skipped: 0`** | 6s |
| `MerchantOwnershipLifecycleTests` (`D02` applock, `D03` Temp/Security suspension, `D04` Fresh TOTP) | `0` | **All passed** (verified in `task-1691` / `task-1746`) | — |
| `EO07_MalformedIfMatchHeader_Returns400InvalidIfMatchHeader_AcrossAllFiveFamilies` (`task-1715`) | `0` | **`Passed: 1, Failed: 0, Skipped: 0`** | 20s |
| `dotnet build src/RetailFlow.Api/RetailFlow.Api.csproj -c Release --no-restore` | `0` | **`0 Warning(s), 0 Error(s)`** | 10.97s |
| `npm --prefix web run build` (`tsc -b && vite build`) | `0` | **`✓ built in 1.44s`** | 11s |
| `git diff --check` | `0` | Clean | <1s |

### 7.4 Remaining External Dependencies / Not Executed Locally
- `deploy/sql/apply-runtime-object-permissions.sql` awaits approved external deployment principal (not executed).
- Live Redis 8 TLS & Playwright E2E shards require CI containers (not executed locally).
- All RF-10, RF-11, and RF-12 changes remain local and uncommitted; remote CI has not yet executed them.
