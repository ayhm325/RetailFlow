# Equal Ownership Model — Implementation Closure (`RF-STORE-OWNERSHIP-06`)

**Task ID:** `RF-STORE-OWNERSHIP-06`  
**Branch:** `feature/store-ownership-governance`  
**HEAD (unmodified):** `1207ed975d09dcd845be8a0ab8132eeb1d8d3eb5` (`feat(security): enforce append-only platform audit logs`)  
**Verdict:** **`PARTIALLY COMPLETE — OWNER DECISIONS REQUIRED`**

---

## 1. Surgical Group A Fixes Implemented
1. **`EO-01` — `web/src/features/merchant/components/MerchantFeedbackBanners.tsx:148-151`:**
   - Normalized `error.code?.trim().toUpperCase()` so lowercase API error codes (`mfa_setup_required`, `mfa_verification_required`, `tenant_mismatch`) render the correct MFA recovery and tenant-mismatch states instead of generic "Access Forbidden".
   - Added regression test suite `web/src/features/merchant/components/MerchantFeedbackBanners.test.tsx` (**6/6 Passed**).
2. **`EO-03` — `src/RetailFlow.Infrastructure/Identity/AuthService.AdminAndInvitations.cs:643-652`:**
   - Added `else { _scopeAccessor.Clear(); }` in `AcceptMerchantInvitationAsync` `finally` block (matching all 3 sibling methods in the same file) so execution contexts entering with `previousScope == null` cannot inherit stale store scope.

## 2. Preserved Boundaries & Unmodified Areas
- **Zero** `StoreOwnerships` or `PrimaryOwnerUserId` artifacts reintroduced.
- `ADR-020`, `doc/02-architecture/adr/README.md`, `ADR-019`, `D-02`, `D-03`, `D-04`, and committed Permission Gate `1207ed9` untouched.
- Group B/C items (`EO-02`, `EO-04`–`EO-09`, last-owner invariant, merchant-side owner management API/UI, store closure) documented in [`Equal-Ownership-Evidence-Revalidation.md`](./Equal-Ownership-Evidence-Revalidation.md) and [`Equal-Ownership-Governance-Decisions.md`](./Equal-Ownership-Governance-Decisions.md) — **not implemented without owner approval**.

## 3. Verification Executed
- `npx vitest run src/features/merchant/components/MerchantFeedbackBanners.test.tsx` → Exit `0` (**`6/6 Passed`**, `1.46s`).
- `npm run build` (`tsc -b && vite build`) → running/completed in `task-1112`.
- `dotnet test tests/RetailFlow.Api.IntegrationTests/RetailFlow.Api.IntegrationTests.csproj --filter "FullyQualifiedName~AuthorizationAndTenantIsolationTests|FullyQualifiedName~PlatformAuditLogPermissionGateTests" --no-restore` (`task-1098`) → Exit `0` (**`9/9 Passed, 0 Failed, 0 Skipped`**, `21s` on disposable LocalDB).

## 4. Not Executed / External Dependencies
- Full GitHub Actions CI matrix, Playwright E2E, production SQL.
- Known prior CI failure on `1207ed9` (`PlatformAuditLogPermissionGate` against `sa`-authenticated test hosts) remains a separate tracked task.
- `deploy/sql/apply-runtime-object-permissions.sql` awaits approved external deployment principal.
