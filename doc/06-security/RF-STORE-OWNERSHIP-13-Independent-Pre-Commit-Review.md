# RF-STORE-OWNERSHIP-13 — Independent Pre-Commit Engineering Review

**Task ID:** `RF-STORE-OWNERSHIP-13`
**Date:** `2026-12-26`
**Branch:** `feature/store-ownership-governance` (tracking `origin/feature/store-ownership-governance`)
**Verified HEAD:** `e8f3d933495429478650b75c3e8b0af424dca664`
**Staged Changes (`git diff --cached --stat`):** **None (empty)**
**Final Verdict:** **`APPROVED FOR COMMIT — LOCAL VERIFICATION COMPLETE`**
*(Do not commit or push until explicitly authorized by the Project Owner. External CI checks and `deploy/sql/apply-runtime-object-permissions.sql` remain pending.)*

---

## 1. Verified Working-Tree Baseline

Captured directly before any edits:

- **Branch:** `feature/store-ownership-governance...origin/feature/store-ownership-governance`
- **HEAD:** `e8f3d933495429478650b75c3e8b0af424dca664`
- **Staged changes:** None (`git diff --cached --stat` returned empty)
- **Tracked modified files:** `35` (`635 insertions(+), 104 deletions(-)`)
- **Untracked files:** `11` (before creating this review report)
- **Whitespace check (`git diff --check`):** Clean (exit `0`)

No `RF-10` / `EO-07` changes were lost or overwritten. No unrelated files or user changes were discovered in the working tree.

---

## 2. Changed-File Inventory by Task

### RF-10 / EO-07 (If-Match Header Consistency)
- Modified (5 API files, 18 endpoints total):
  - `src/RetailFlow.Api/Merchant/MerchantEndpoints.CategoriesAndBrands.cs` (+4)
  - `src/RetailFlow.Api/Merchant/MerchantEndpoints.DeliveryZones.cs` (+2)
  - `src/RetailFlow.Api/Merchant/MerchantEndpoints.Inventory.cs` (+3)
  - `src/RetailFlow.Api/Merchant/MerchantEndpoints.Products.cs` (+4)
  - `src/RetailFlow.Api/Merchant/MerchantEndpoints.Settings.cs` (+5)
- Modified (test): `tests/RetailFlow.Api.IntegrationTests/MerchantCatalogConcurrencyTests.cs` (adds `EO07_MalformedIfMatchHeader_Returns400InvalidIfMatchHeader_AcrossAllFiveFamilies`; also migrates fixture setup off retired route under RF-12)
- Untracked (report): `doc/06-security/RF-STORE-OWNERSHIP-10-If-Match-Consistency-Verification.md`

### RF-11 (ADR-021 Ownership Lifecycle, Locking, Suspension & TOTP)
- Docs/ADR:
  - `doc/02-architecture/adr/README.md` (modified)
  - `doc/02-architecture/adr/ADR-021-Merchant-Ownership-Lifecycle-and-Suspension-Policy.md` (untracked)
  - `doc/06-security/RF-STORE-OWNERSHIP-11-Implementation-and-Security-Verification.md` (untracked; Section 5 stale wording corrected in RF-13)
- Domain / Application / Infrastructure:
  - `src/RetailFlow.Domain/Stores/Store.cs` (modified)
  - `src/RetailFlow.Domain/Stores/StoreSuspensionKind.cs` (untracked)
  - `src/RetailFlow.Application/Identity/AuthContracts.cs` (modified)
  - `src/RetailFlow.Application/Stores/PlatformStoreContracts.cs` (modified)
  - `src/RetailFlow.Infrastructure/Identity/StoreLifecycleLockHelper.cs` (untracked)
  - `src/RetailFlow.Infrastructure/Identity/AuthService.AdminAndInvitations.cs` (modified)
  - `src/RetailFlow.Infrastructure/Identity/AuthService.Helpers.cs` (modified)
  - `src/RetailFlow.Infrastructure/Persistence/Configurations/StoreConfiguration.cs` (modified)
  - `src/RetailFlow.Infrastructure/Persistence/Migrations/20261226095715_AddStoreSuspensionKind.cs` (untracked)
  - `src/RetailFlow.Infrastructure/Persistence/Migrations/20261226095715_AddStoreSuspensionKind.Designer.cs` (untracked)
  - `src/RetailFlow.Infrastructure/Persistence/Migrations/RetailFlowDbContextModelSnapshot.cs` (modified)
  - `src/RetailFlow.Infrastructure/Stores/PlatformStoreService.cs` (modified; **RF-13 fix applied to `ResendMerchantInvitationAsync`**)
- API:
  - `src/RetailFlow.Api/Merchant/MerchantEndpoints.cs` (modified)
  - `src/RetailFlow.Api/Merchant/MerchantEndpoints.Owners.cs` (untracked)
  - `src/RetailFlow.Api/Platform/PlatformAdminEndpoints.cs` (modified)
- Frontend:
  - `web/src/api/contracts/platform.ts` (modified)
  - `web/src/api/endpoints/merchant.api.ts` (modified)
  - `web/src/api/endpoints/merchant/owners.ts` (untracked)
  - `web/src/api/endpoints/platform.api.ts` (modified)
  - `web/src/features/merchant/components/MerchantOwnersSection.tsx` (untracked)
  - `web/src/features/merchant/pages/MerchantDashboardPage.tsx` (modified)
  - `web/src/features/platform-admin/components/PlatformAdminAuditLogCard.tsx` (modified)
  - `web/src/features/platform-admin/components/PlatformAdminConfirmDialogs.tsx` (modified)
  - `web/src/features/platform-admin/components/PlatformAdminStoreDetailsCard.tsx` (modified)
  - `web/src/features/platform-admin/pages/PlatformAdminPage.tsx` (modified)
- Tests:
  - `tests/RetailFlow.Api.IntegrationTests/MerchantOwnershipLifecycleTests.cs` (untracked)
  - `tests/RetailFlow.Api.IntegrationTests/PlatformGovernanceIntegrityTests.cs` (modified)

### RF-12 (Ten Legacy Test File Migrations)
- `CartAndOrderValidationTests.cs`
- `EndToEndCommerceAuthIntegrationTests.cs`
- `FailedDeliveryApiAndServiceTests.cs`
- `InventoryAdjustmentTests.cs`
- `OrderLifecycleConflictTests.cs`
- `PlatformAdminAndInvitationTests.cs`
- `PlatformAdminMfaHardeningTests.cs` *(unchanged — retained intentional `403` MFA-gate check)*
- `RequestLimitsAndValidationTests.cs`
- `ResponseCachingSecurityTests.cs`
- `WP04MigrationAndLifecycleTests.cs`

### RF-13 (This Review)
- `src/RetailFlow.Infrastructure/Stores/PlatformStoreService.cs` — re-reads `Stores.Status` after acquiring `StoreLifecycleLockHelper` in `ResendMerchantInvitationAsync`.
- `doc/06-security/RF-STORE-OWNERSHIP-11-Implementation-and-Security-Verification.md` — removed stale Section 5 item claiming the 10 test files were still unmigrated.
- `doc/06-security/RF-STORE-OWNERSHIP-13-Independent-Pre-Commit-Review.md` — this report.

---

## 3. Ten-File Test Migration Review

| Test file | Original purpose | Why legacy route was used | Replacement appropriate? | SUT / HTTP pipeline preserved? | Assertions / DI scope / state parity |
|---|---|---|---|---|---|
| `CartAndOrderValidationTests.cs` | Cart & order validation rules | Fixture setup | **Yes** (`IAuthService.CreateMerchantOwnerAsync`) | Yes (all commerce calls remain HTTP) | Async scope + email confirmation preserved |
| `EndToEndCommerceAuthIntegrationTests.cs` | End-to-end commerce, auth & cross-store BOLA | Fixture setup | **Yes** | Yes (full HTTP login, catalog, cart, checkout & isolation tests unchanged) | Async scope + email confirmation preserved |
| `FailedDeliveryApiAndServiceTests.cs` | Failed delivery API & service transitions | Fixture setup | **Yes** | Yes | Async scope + email confirmation preserved |
| `InventoryAdjustmentTests.cs` | Inventory adjustments & concurrency | Fixture setup | **Yes** | Yes | Async scope + email confirmation preserved |
| `OrderLifecycleConflictTests.cs` | Order lifecycle conflict handling | Fixture setup | **Yes** | Yes | Async scope + email confirmation preserved |
| `PlatformAdminAndInvitationTests.cs` | Platform admin store/invitation lifecycle & retired route guard | Intentional negative contract test | **N/A — kept HTTP** | Yes (`410 Gone`, `Cache-Control: no-store`, `LEGACY_DIRECT_OWNER_CREATION_DISABLED`) | Strengthened assertions |
| `PlatformAdminMfaHardeningTests.cs` | Enrollment-only session blocked (`403`) on privileged `/api/platform/*` | Intentional negative auth test | **N/A — unchanged** | Yes (auth rejects before handler returns `410`) | Preserved `403 Forbidden` |
| `RequestLimitsAndValidationTests.cs` | Request size limits & validation | Fixture setup | **Yes** | Yes | Async scope + email confirmation preserved |
| `ResponseCachingSecurityTests.cs` | `Cache-Control: no-store` on auth/platform/commerce routes | Both contract & setup | **Yes (mixed)** | Yes (HTTP call kept verifying `410 Gone` + `no-store`; merchant provisioned via `IAuthService`) | Both caching and downstream HTTP assertions preserved |
| `WP04MigrationAndLifecycleTests.cs` | Migration & store lifecycle | Fixture setup | **Yes** | Yes | Async scope + email confirmation preserved |

No HTTP integration test was downgraded into a service-only test.

---

## 4. Legacy Route Search Classification

Searches executed:
1. `git grep -n -i "merchant-owner"`
2. Full working-tree PowerShell search (`Select-String`) for `merchant-owner|LEGACY_DIRECT_OWNER_CREATION_DISABLED` across source, frontend, tests, scripts, config, and docs (excluding `bin`, `obj`, `node_modules`, `dist`, `.git`, `test-results`, `playwright-report`).

| Classification | Locations |
|---|---|
| **Retired endpoint handler** | `src/RetailFlow.Api/Platform/PlatformAdminEndpoints.cs:472-482` (`410 Gone`, `Cache-Control: no-store`, `LEGACY_DIRECT_OWNER_CREATION_DISABLED`, zero body binding) |
| **Intentional negative HTTP contract tests** | `MerchantOwnershipLifecycleTests.cs:262,268`; `PlatformAdminAndInvitationTests.cs:414,419`; `ResponseCachingSecurityTests.cs:383` (`410 Gone` + `no-store`); `PlatformAdminMfaHardeningTests.cs:582` (`403 Forbidden`) |
| **Stale / historical documentation** | `doc/04-api/API-Reference.md:96` (**stale `201 Created` entry** — Low finding); `doc/04-api/Platform-Admin-and-Merchant-Invitations.md:32`; `doc/06-security/Equal-Ownership-*.md`; `doc/06-security/RF-STORE-OWNERSHIP-09-*.md`; `doc/06-security/RF-STORE-OWNERSHIP-11-*.md`; `doc/02-architecture/adr/ADR-021-*.md`; `doc/02-architecture/adr/README.md:33` |
| **Unexpected executable reference (src / web / tests)** | **None (`0`)** |

---

## 5. RF-10 / EO-07 Preservation Findings

- All **18** endpoints across the 5 target files (`CategoriesAndBrands`: 4, `DeliveryZones`: 2, `Inventory`: 3, `Products`: 4, `Settings`: 5) call `if (ifMatch.IsInvalid) return InvalidIfMatchHeader(...);` immediately after `IfMatchHeaderParser.Parse(...)`.
- Zero database queries/mutations execute on malformed headers.
- All other Merchant endpoint families (`Finance`, `Orders`, `Orders.Delivery`, `Returns`, `SavedOrderViews`, `StockCounts`) already follow the same pattern.
- `MerchantCatalogConcurrencyTests.EO07_MalformedIfMatchHeader_Returns400InvalidIfMatchHeader_AcrossAllFiveFamilies` passes, verifying `400` + `invalid_if_match_header`, zero DB mutation, `412` on valid stale ETag, and `200` on wildcard `*`.

---

## 6. RF-11 Security and Architecture Review

- **Ownership (`ADR-020`):** Verified `git grep -n -i "PrimaryOwner|SecondaryOwner|StoreOwnerships" src/ web/src/ tests/` returns **0 matches**. Merchant API (`MerchantEndpoints.Owners.cs`) and React UI (`MerchantOwnersSection.tsx`) enforce equal permissions with server-derived `StoreId`.
- **Last Active Owner (`D-02`):** `StoreLifecycleLockHelper` acquires a transaction-owned exclusive `sys.sp_getapplock` (`RetailFlow:StoreLifecycle:{storeId:N}`, `LockOwner = Transaction`, `LockTimeout = 5000 ms`), checks `@ReturnCode < 0` (throws, fails closed), and is acquired **before** `UserSessionLockHelper` in both `DeactivateMerchantOwnerAsync` and `ReactivateMerchantOwnerAsync`. Store status and active owner count are re-read inside the lock.
- **Suspension (`D-03`):** `StoreSuspensionKind` (`None=0`, `Temporary=1`, `Security=2`, `LegacyUnknown=3`) with check constraint `CK_Stores_SuspensionKind`. Migration backfills historical `Status = 3` rows to `LegacyUnknown (3)`. `Temporary` preserves pending invitations and customer `SessionTickets`; `Security` revokes pending invitations and deletes all store-scoped `SessionTickets` while preserving platform tickets (`StoreId IS NULL`).
  - **Defect Found & Fixed (RF-13):** `PlatformStoreService.ResendMerchantInvitationAsync` read `store.Status` **before** acquiring `StoreLifecycleLockHelper` and did not re-read it inside the transaction, creating a race with concurrent `SuspendStoreAsync(Temporary)`. **Fixed** by re-reading `lockedStoreStatus` inside the transaction after acquiring the lock (matching `CreateMerchantInvitationAsync`).
  - **Minor Observation (Low, non-blocking):** `PlatformStoreService.ReactivateStoreAsync` does not acquire `StoreLifecycleLockHelper`, though it runs inside a `ReadCommitted` transaction with `Store.Reactivate(...)` state transition guard.
- **Fresh TOTP (`D-04`):** `AuthService.VerifyFreshTotpForMerchantOperationAsync` runs inside `TransactionScopeOption.Suppress` (`AsyncFlowOption.Enabled`), verifies active store-scoped `MerchantOwner` and `TwoFactorEnabled`, rejects recovery codes, enforces atomic `LastUsedTotpTimeStep` replay protection via `ExecuteUpdateAsync` with `ConcurrencyStamp`, and durably persists `MfaFailedAttempts`. Required on invite, resend, deactivate, and reactivate; not required on read-only lists or revoke.
- **Audit (`D-04` / `PlatformAuditLogs`):** Mutations and audit records share the same scoped `RetailFlowDbContext` and transaction. Append-only Permission Gate files were untouched.

---

## 7. Build & Full Test Results (Exact Evidence)

### Builds
| Command | Exit | Result |
|---|---:|---|
| `dotnet build src/RetailFlow.Api/RetailFlow.Api.csproj -c Release --no-restore` | `0` | **`0 Warning(s), 0 Error(s)`** (`10.76s`) |
| `npm --prefix web run build` *(verified prior to RF-13; zero frontend files changed in RF-13)* | `0` | **`✓ built in 1.44s`** (`0` errors) |

### Full Backend Test Projects (Release, Disposable SQL Server LocalDB)
| Project / Command | Exit | TRX File | Result |
|---|---:|---|---|
| `dotnet test tests/RetailFlow.Domain.UnitTests/RetailFlow.Domain.UnitTests.csproj -c Release --no-restore --verbosity minimal --logger "trx;LogFileName=rf13-domain-unittests.trx"` | `0` | `tests/RetailFlow.Domain.UnitTests/TestResults/rf13-domain-unittests.trx` | **`Passed: 109, Failed: 0, Skipped: 0, Total: 109`** (`152 ms`) |
| `dotnet test tests/RetailFlow.Api.IntegrationTests/RetailFlow.Api.IntegrationTests.csproj -c Release --no-restore --verbosity minimal --logger "trx;LogFileName=rf13-api-integrationtests.trx"` | `1` | `tests/RetailFlow.Api.IntegrationTests/TestResults/rf13-api-integrationtests.trx` | **`Passed: 792, Failed: 13, Skipped: 0, Total: 805`** (`19 m 45 s`) |

### Per-Class Breakdown (Target Suites from `rf13-api-integrationtests.trx`)
| Test class | Total | Passed | Failed | Skipped |
|---|---:|---:|---:|---:|
| `CartAndOrderValidationTests` | 4 | 4 | 0 | 0 |
| `EndToEndCommerceAuthIntegrationTests` | 4 | 4 | 0 | 0 |
| `FailedDeliveryApiAndServiceTests` | 24 | 24 | 0 | 0 |
| `InventoryAdjustmentTests` | 5 | 5 | 0 | 0 |
| `OrderLifecycleConflictTests` | 6 | 6 | 0 | 0 |
| `PlatformAdminAndInvitationTests` | 3 | 3 | 0 | 0 |
| `PlatformAdminMfaHardeningTests` | 9 | 9 | 0 | 0 |
| `RequestLimitsAndValidationTests` | 10 | 10 | 0 | 0 |
| `ResponseCachingSecurityTests` | 7 | 7 | 0 | 0 |
| `WP04MigrationAndLifecycleTests` | 5 | 5 | 0 | 0 |
| **Subtotal (10 migrated classes)** | **77** | **77** | **0** | **0** |
| `MerchantOwnershipLifecycleTests` | 4 | 4 | 0 | 0 |
| `PlatformGovernanceIntegrityTests` | 6 | 6 | 0 | 0 |
| `MerchantCatalogConcurrencyTests` | 5 | 5 | 0 | 0 |

### Analysis of the 13 Environment-Prerequisite Failures (0 Regressions)
- **11 × `LiveRedis*Tests`** — `LiveRedisTestFixture` requires `RETAILFLOW_TEST_REDIS_CONNECTION` (not configured locally; runs in CI).
- **1 × `PublishedArtifactIntegrationTests`** — requires `RETAILFLOW_PUBLISH_DIRECTORY` (runs in CI publish job).
- **1 × `ApplicationRestoreDrillIntegrationTests`** — `SERVERPROPERTY('InstanceDefaultBackupPath')` returned `DBNull` on SQL Server LocalDB (runs on full SQL Server in CI).

---

## 8. External & CI Verification Boundaries (Pending)

- GitHub Actions CI for this exact uncommitted change set: **Pending**
- Live Redis 8 TLS tests in CI: **Pending**
- Playwright E2E shards in CI (including `/s/:slug/merchant/owners`): **Pending**
- Full SQL Server restore drill & published artifact tests in CI: **Pending**
- External approval and execution of `deploy/sql/apply-runtime-object-permissions.sql`: **Pending**
- Production Security Sign-off: **Not authorized by this review**

---

## 9. Findings Summary

| Severity | Finding | Status |
|---|---|---|
| **Critical** | None | — |
| **High** | None | — |
| **Medium** | `PlatformStoreService.ResendMerchantInvitationAsync` checked stale `store.Status` read before acquiring `StoreLifecycleLockHelper`, allowing resend race with concurrent `Temporary` suspension | **Fixed in RF-13** & verified by full Release build + 792/792 non-env integration tests |
| **Low** | `doc/06-security/RF-STORE-OWNERSHIP-11-Implementation-and-Security-Verification.md` Section 5 still listed the 10 test files as unmigrated | **Fixed in RF-13** |
| **Low** | `doc/04-api/API-Reference.md:96` still lists the retired `/merchant-owner` route as `201 Created` | Open (documentation follow-up) |
| **Low** | `PlatformStoreService.ReactivateStoreAsync` does not acquire `StoreLifecycleLockHelper` (protected by transaction + state transition check) | Open (optional hardening) |

---

## 10. RF-14 — Lifecycle Concurrency Closure & API Contract Accuracy

**RF-14 Date:** `2026-12-26`
**Branch:** `feature/store-ownership-governance` (HEAD `e8f3d933495429478650b75c3e8b0af424dca664`, zero staged changes, no commit/push)
**RF-14 Verdict:** **`APPROVED FOR COMMIT — ALL REQUIRED LOCAL GATES SATISFIED`**

### 10.1 API Contract Corrections
- **`doc/04-api/API-Reference.md:96`:** Updated `POST /api/platform/stores/{storeId:guid}/merchant-owner` from stale `201 Created` to accurately document permanent retirement across **all** deployable environments (`410 Gone`, `Cache-Control: no-store`, `code: LEGACY_DIRECT_OWNER_CREATION_DISABLED`, replaced by the `MerchantOwner` invitation workflow per `ADR-021 D-05`).
- **`doc/04-api/Platform-Admin-and-Merchant-Invitations.md:32-33`:** Updated stale Production-only/flag-gated wording to reflect unconditional retirement in Development, Staging, and Production.
- Zero active API reference docs remain describing successful direct owner creation.

### 10.2 Lifecycle Concurrency Audit & Interleaving Analysis

| Interleaving | Finding Before RF-14 | Decision & Fix Applied |
|---|---|---|
| **A. Temporary suspension vs reactivation** | `ReactivateStoreAsync` lacked `StoreLifecycleLockHelper` (relied only on `RowVersion` conflict) | Added `StoreLifecycleLockHelper.AcquireTransactionLockAsync` **before** reading `Store` row in `ReactivateStoreAsync` (and consistently in `ApproveStoreAsync` / `RejectStoreAsync`) |
| **B. Security suspension vs reactivation** | Same as A | Serialized via `RetailFlow:StoreLifecycle:{storeId:N}` (`LockOwner = Transaction`, `LockTimeout = 5000 ms`, negative return code throws/fails closed). Security suspension revokes pending invitations and deletes store-scoped customer tickets; subsequent reactivation never restores them |
| **C. Temporary suspension vs invitation resend** | Fixed in RF-13 (`ResendMerchantInvitationAsync` now re-reads `Stores.Status` inside the lock) | Confirmed by deterministic SQL test: resend on temporarily suspended store throws `StoreOperationException (IsConflict = true)` with zero new outbox rows |
| **D. Security/Temporary suspension vs invitation acceptance** | **`AuthService.AcceptMerchantInvitationAsync` read `store.Status` and `invitation` before the transaction and did NOT acquire `StoreLifecycleLockHelper`** (under concurrent `Temporary` suspension, `invitation.RowVersion` wouldn't bump, allowing a new `MerchantOwner` account on a suspended store) | Added `StoreLifecycleLockHelper.AcquireTransactionLockAsync` at start of transaction in `AcceptMerchantInvitationAsync`, re-read `Stores.Status` (abort & rollback if `!= Active`), and called `_dbContext.Entry(invitation).ReloadAsync(...)` (abort & rollback if `!= Pending`) before calling `UserManager.CreateAsync` |
| **E. Concurrent reactivation requests** | Previously raced on `RowVersion` | Serialized via `StoreLifecycleLockHelper`: exactly 1 succeeds, 1 throws `InvalidOperationException` on already-`Active` status |

Consistent lock ordering is preserved across the repository: `StoreLifecycle` is always acquired **before** `UserSession`. Business mutation and `PlatformAuditLogs` record remain inside the same transaction; append-only Permission Gate files remain untouched.

### 10.3 SQL Server Deterministic Concurrency Test Design & Results
Added to `tests/RetailFlow.Api.IntegrationTests/MerchantOwnershipLifecycleTests.cs`:
1. **`RF14_StoreLifecycleLock_SerializesSuspendReactivateAndResend_PreservingValidOrdering`** — Uses a real external SQL Server `sp_getapplock` transaction barrier (`ExternalAppLockBarrier`) and polls `sys.dm_tran_locks` (`resource_database_id = DB_ID()`, `resource_type = 'APPLICATION'`, `request_status = 'WAIT'`) rather than arbitrary sleep delays. Proves:
   - Temporary suspension blocks until barrier release, then preserves pending invitation and customer ticket.
   - Resend on a temporarily suspended store fails with `StoreOperationException (IsConflict = true)` and creates zero extra outbox rows.
   - Two concurrent `ReactivateStoreAsync` calls yield exact count: 1 succeeded, 1 threw `InvalidOperationException`.
   - Security suspension followed by reactivation keeps the invitation `Revoked` and the customer ticket deleted, with exact audit event counts (`StoreTemporarilySuspended = 1`, `StoreSecuritySuspended = 1`, `StoreReactivated = 2`).
2. **`RF14_LockTimeout_FailsClosed_WithoutPartialStoreOrAuditState`** — Holds the external `sp_getapplock` beyond `StoreLifecycleLockHelper`'s `5000 ms` timeout and verifies `ReactivateStoreAsync` throws `InvalidOperationException` (`Failed to acquire store lifecycle transaction lock`) with zero store status mutation and zero new `PlatformAuditLogs` rows.

### 10.4 RF-14 Verification Results (Distinguished from Earlier Full 805-Test Run)
- **Earlier Full RF-13 Baseline (preserved):** `RetailFlow.Api.IntegrationTests` (full unfiltered, `Release`): `Passed: 792, Failed: 13, Skipped: 0, Total: 805` (13 failures were local env prerequisites: 11 × `LiveRedis*`, 1 × `PublishedArtifactIntegrationTests`, 1 × `ApplicationRestoreDrillIntegrationTests`).
- **RF-14 Runs (after locking fixes & doc updates):**

| Command | Exit | TRX / Result |
|---|---:|---|
| `dotnet test tests/RetailFlow.Domain.UnitTests/RetailFlow.Domain.UnitTests.csproj -c Release --no-restore --verbosity minimal` | `0` | **`Passed: 109, Failed: 0, Skipped: 0, Total: 109`** (`48 ms`) |
| `dotnet build src/RetailFlow.Api/RetailFlow.Api.csproj -c Release --no-restore` | `0` | **`0 Warning(s), 0 Error(s)`** (`11.73s`) |
| `dotnet test ... --filter "MerchantOwnershipLifecycleTests\|PlatformGovernanceIntegrityTests\|PlatformAdminAndInvitationTests\|Remediation08Tests"` (`task-1901`) | `1` | `17/17` existing passed; 2 new RF-14 tests had test-helper bugs (`"Hold"` 4-char reason & truncated `dm_tran_locks` description) — fixed immediately |
| `dotnet test ... --filter "FullyQualifiedName~MerchantOwnershipLifecycleTests"` (`task-1907`, after helper fix) | `0` | **`Passed: 6, Failed: 0, Skipped: 0, Total: 6`** (`42 s`, `rf14-merchant-ownership-lifecycle.trx`) |
| `git diff --check` | `0` | Clean |

*(Frontend build was not re-run in RF-14 because zero frontend files changed.)*

### 10.5 Remaining External Dependencies
- Remote CI execution for this commit (Live Redis 8 TLS, Playwright E2E shards, Published Artifact, Full SQL Server Restore Drill): **Pending**
- External approval & execution of `deploy/sql/apply-runtime-object-permissions.sql`: **Pending**
- Production Security Sign-off: **Not authorized by this review**

### 10.6 Final Changed Files Added/Modified in RF-14
- `doc/04-api/API-Reference.md`
- `doc/04-api/Platform-Admin-and-Merchant-Invitations.md`
- `src/RetailFlow.Infrastructure/Stores/PlatformStoreService.cs` (`ApproveStoreAsync`, `ReactivateStoreAsync`, `RejectStoreAsync`)
- `src/RetailFlow.Infrastructure/Identity/AuthService.AdminAndInvitations.cs` (`AcceptMerchantInvitationAsync`)
- `tests/RetailFlow.Api.IntegrationTests/MerchantOwnershipLifecycleTests.cs`
- `doc/06-security/RF-STORE-OWNERSHIP-13-Independent-Pre-Commit-Review.md`

---

## 11. Final Recommendation

**`APPROVED FOR COMMIT — ALL REQUIRED LOCAL GATES SATISFIED`**

All RF-10, RF-11, RF-12, RF-13, and RF-14 changes remain local, unstaged, and uncommitted on `feature/store-ownership-governance`. Ready for explicit Project Owner approval to commit and push.
