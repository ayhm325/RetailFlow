# RF-STORE-OWNERSHIP-08 — Controlled Remediation & Verification Report

**Task ID:** `RF-STORE-OWNERSHIP-08`  
**Branch:** `feature/store-ownership-governance`  
**HEAD (unmodified):** `1207ed975d09dcd845be8a0ab8132eeb1d8d3eb5` (`feat(security): enforce append-only platform audit logs`)  
**Status:** **`COMPLETED — READY FOR INDEPENDENT REVIEW`**  
**Deferred:** `EO-07` (`If-Match` upfront check consistency on 5 merchant endpoint files) deferred to a separate task per instruction.  
**Boundaries:** Zero commits, pushes, merges, deployments, or production database operations.

---

## 1. Phase-by-Phase Execution Summary

### Phase 1 — `CI-GATE`
- **Root cause:** `PlatformAuditLogPermissionGate` failed closed outside `Development` because 5 integration test files used `sa` against `RetailFlowTest_*` DBs, and `frontend-e2e` in `.github/workflows/ci.yml` ran the API with `ASPNETCORE_ENVIRONMENT=Production` as `sa` on `RetailFlowE2E`.
- **Changes (no Production security weakened):**
  - Applied `TestPlatformAuditLogPermissionHelper.UseAuthorizedGateForTestOnly(builder)` to:
    - `tests/RetailFlow.Api.IntegrationTests/LiveRedisRateLimitingTests.cs`
    - `tests/RetailFlow.Api.IntegrationTests/LiveRedisGlobalRateLimiterTests.cs`
    - `tests/RetailFlow.Api.IntegrationTests/SecCode03RateLimitingTests.cs` (both non-Dev builders)
    - `tests/RetailFlow.Api.IntegrationTests/GlobalRateLimiterSecurityTests.cs`
    - `tests/RetailFlow.Api.IntegrationTests/PublicStoreCatalogIntegrationTests.cs` (`CreateProductionFactory`)
  - Updated `.github/workflows/ci.yml` (`frontend-e2e`) to create a least-privilege SQL login/user `retailflow_e2e_app` in `retailflow_runtime_role` with `DENY UPDATE, DELETE ON OBJECT::[dbo].[PlatformAuditLogs]`, pass `PlatformAuditLogPermissions__ExpectedDatabaseName=RetailFlowE2E`, and run the E2E host as `retailflow_e2e_app` (never `sa`).
- **Verification:** `task-1198` → **`10/10 Passed, 0 Failed, 0 Skipped`** (`45s`, disposable LocalDB). *(Live Redis 8 TLS tests and Playwright E2E require CI containers and were not executed locally.)*

### Phase 2 — `D-03` (Retire Scoped Platform Role Mutation)
- **Changes:**
  - `src/RetailFlow.Api/Platform/PlatformAdminEndpoints.cs`:
    - Permanently retired `POST /api/platform/admins/{userId:guid}/roles` with a **no-body handler** returning `410 Gone`, `Cache-Control: no-store`, and `code = "PLATFORM_SCOPED_ROLES_DISABLED"`.
    - Removed `.RequireAuthorization(IdentityRoleNames.PlatformSuperAdmin)` from `GET /api/platform/admins` and `.RequireAuthorization(IdentityRoleNames.PlatformSecurity)` from `GET /api/platform/audit-logs/export` (both inherit `"PlatformAdmin"`).
  - `src/RetailFlow.Api/Hosting/ProductHostExtensions.cs`:
    - Removed the 4 obsolete policies (`PlatformSuperAdmin`, `PlatformOperations`, `PlatformSecurity`, `PlatformSupport`); kept `"PlatformAdmin"` with `RequireAdminMfa` intact.
  - `web/src/features/platform-admin/components/PlatformAdminAccessCard.tsx`:
    - Removed interactive scoped-role checkboxes/save button; kept read-only `PlatformAdmin` account list with clear notice.
- **Verification:** Frontend `npm run build` (`tsc -b && vite build`, `task-1225`) → Exit `0`, `✓ built in 2.03s`. Backend `D03_RetiredPoliciesRemoved_AndRoleMutationEndpointReturns410NoStore` passed (malformed body proves zero body binding before returning `410 Gone`).

### Phase 3 — `D-04` (Atomic Audit Writes for 6 Platform Mutations)
- **Changes:**
  - Added backward-compatible `PlatformAuditActor? actor` overloads to:
    - `src/RetailFlow.Application/Stores/PlatformStoreContracts.cs` & `src/RetailFlow.Infrastructure/Stores/PlatformStoreService.cs`: `CreateStoreAsync`, `UpdateStoreAsync`, `CreateMerchantInvitationAsync`, `ResendMerchantInvitationAsync`, `RevokeMerchantInvitationAsync` (each wrapped in `IsolationLevel.ReadCommitted` transaction with `_auditLogService.RecordAsync(...)` before `tx.CommitAsync`).
    - `src/RetailFlow.Application/Identity/AuthContracts.cs` & `src/RetailFlow.Infrastructure/Identity/AuthService.Registration.cs`: `CreateMerchantOwnerAsync` (calls `_auditLogService.RecordAsync(...)` inside existing `tx` before `tx.CommitAsync`).
  - `src/RetailFlow.Api/Platform/PlatformAdminEndpoints.cs`: Passes `ExtractAuditActor(httpContext, user)` into all 6 service calls and removes all 6 post-commit `RecordAuditAsync` calls and the unused `RecordAuditAsync` helper.
- **Verification:** `D04_AuditFailureRollsBackPlatformMutations_AndSuccessWritesAuditInSameTransaction` proved throwing `IPlatformAuditLogService.RecordAsync` rolls back `CreateStore`, `UpdateStore`, `CreateMerchantInvitation`, `ResendMerchantInvitation`, and `RevokeMerchantInvitation`, and successful `CreateStore` persists `StoreCreated` atomically.

### Phase 4 — `EO-03b` (`ResolveValidMerchantChallengeAsync` Scope Cleanup)
- **Change:** `src/RetailFlow.Infrastructure/Identity/AuthService.MfaChallenges.cs` — added `else { _scopeAccessor.Clear(); }` when `previousScope == null`.
- **Verification:** `EO03b_ResolveValidMerchantChallenge_RestoresOrClearsScopeAccessor` verified both `previousScope == null` (stays `null`) and `previousScope == Store B` (restored to `Store B`).

---

## 2. Final Verification Results
| Command / Suite | Exit Code | Result | Duration |
|---|---:|---|---|
| `task-1198` (`CI-GATE` SQL tests incl. `PlatformAuditLogPermissionGateTests`) | `0` | **10/10 Passed, 0 Failed, 0 Skipped** | 45s |
| `task-1225` (`web` `npm run build`: `tsc -b && vite build`) | `0` | **Succeeded** (`✓ built in 2.03s`) | 13s |
| `task-1275` (`Remediation08Tests \| PlatformGovernanceIntegrityTests \| PlatformAdminAndInvitationTests \| AuthorizationAndTenantIsolationTests \| PlatformAuditLogPermissionGateTests`) | `0` | **21/21 Passed, 0 Failed, 0 Skipped** | 51s |
| `git diff --check` | `0` | Clean | <1s |

*(Not executed locally: Live Redis 8 TLS tests, Playwright E2E CI shards, production SQL.)*

---

## 3. Remaining Risks & External Dependencies
- `EO-07` (`If-Match` upfront header validation consistency on 5 merchant endpoint files) remains intentionally deferred.
- `IPlatformAccessService.UpdateAdminRolesAsync` and scoped role constants remain in the repository for historical/service-test compatibility (`PlatformGovernanceIntegrityTests`) and are unreachable via HTTP (`410 Gone`).
- `deploy/sql/apply-runtime-object-permissions.sql` awaits approved external deployment principal.
- Open governance decisions from `Equal-Ownership-Governance-Decisions.md` remain awaiting Project Owner approval.
