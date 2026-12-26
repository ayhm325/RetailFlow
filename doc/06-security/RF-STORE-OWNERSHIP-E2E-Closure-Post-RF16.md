# RF-STORE-OWNERSHIP — Browser E2E Verification & Engineering Closure (Post RF-16)

**Date:** `2026-12-26`
**Branch:** `feature/store-ownership-governance`
**Baseline HEAD:** `517de63beb3c6bc4d5d96513b32aec72f552fd88` (`fix(web): resolve react-hooks/set-state-in-effect in MerchantOwnersSection (RF-16)`)
**Verdict:** **`APPROVED FOR NEXT REVIEW`**
*(Local changes remain unstaged and uncommitted. External SQL permission script and Production Security Sign-off remain pending.)*

---

## 1. Baseline & GitHub Actions Run `#1246` (`51940533527`)

- **Local HEAD matches CI `headSha`:** `517de63beb3c6bc4d5d96513b32aec72f552fd88`.
- **Previous `react-hooks/set-state-in-effect` failure resolved in CI:** `Frontend Quality Gates (React / TypeScript)` → **`success`**.
- **Jobs snapshot at report time:**
  - `Container Image Supply Chain & Trivy Gate`: **`success`**
  - `SQL Integration Shard 1`: **`success`**
  - `SQL Integration Shard 2`: **`success`**
  - `SQL Integration Shard 3`: **`success`**
  - `Redis Integration (Redis 8 & SQL Server 2022)`: **`success`**
  - `Frontend Quality Gates (React / TypeScript)`: **`success`**
  - `Product Host Build, Unit & Spike Tests`: **`success`**
  - `Backup Operations Security & Integrity Tests`: **`success`**
  - `Edge TLS, Nginx Runtime & Compose Validation`: **`success`**
  - `Frontend Browser E2E & Axe-Core (Playwright Shard 1/3)`: **`success`**
  - `Frontend Browser E2E & Axe-Core (Playwright Shard 2/3)`: **`success`**
  - `Frontend Browser E2E & Axe-Core (Playwright Shard 3/3)`: **`success`**
  - `Windows PowerShell 5.1 publish compatibility`: `in_progress` at last check (not claimed passed until completed).

---

## 2. E2E Coverage Gap & Test Layer Strategy

- Existing `web/e2e/merchant-operations.spec.ts` covers live-backend merchant catalog/order flows; it had **no browser E2E spec** for `/s/{slug}/merchant/owners`.
- Following the established pattern in `web/e2e/merchant-mfa.spec.ts`, added **`web/e2e/merchant-owners.spec.ts`** using Playwright `page.route(...)` against the local HTTPS Vite dev server.
- **Layer responsibility boundary (explicit):**
  - Mocked-API Playwright E2E verifies browser routing, rendering, equal-owner UI, fresh TOTP gating, resend/revoke/deactivate/reactivate interactions, `409 last_active_owner_blocked` alert display, cross-store navigation state clearing (`key={\`owners:${slug}\`}`), and zero raw token leaks in DOM/URL/console.
  - It does **not** prove server-side authorization, tenant isolation, or SQL locking — those are verified by backend SQL Server integration tests (`MerchantOwnershipLifecycleTests`, `AuthorizationAndTenantIsolationTests`, `PlatformGovernanceIntegrityTests`, and CI Shards 1–3).

---

## 3. E2E Scenarios Implemented (`web/e2e/merchant-owners.spec.ts`)

1. **`renders owners & invitations, enforces equal-owner UI, validates fresh TOTP, handles invite/resend/revoke/deactivate/reactivate, and leaks no tokens`**
   - Verifies both equal owners & pending invitation render with zero `Primary Owner`/`Secondary Owner` hierarchy.
   - Verifies invite without fresh TOTP shows `role="alert"` and sends zero `POST` requests.
   - Verifies invite with fresh TOTP updates the list and clears `#ownerTotpCode`.
   - Verifies resend with fresh TOTP and revoke without TOTP.
   - Verifies self-deactivation button is disabled and peer deactivate/reactivate succeed with fresh TOTP.
   - Verifies zero page errors, console token leaks, URL token leaks, or DOM token leaks.
2. **`displays API failure and last-active-owner 409 error clearly`**
   - Verifies HTTP `500` renders `role="alert"`, Refresh recovers cleanly, and HTTP `409` (`last_active_owner_blocked`) displays the protection message clearly.
3. **`does not expose Store A owners or invitations after navigating to Store B`**
   - Navigates `/s/store-a/merchant/owners` → `/s/store-b/merchant/owners` and asserts Store A owners/invitations are completely cleared.

---

## 4. Exact Verification Commands & Results

| Command | Exit | Result |
|---|---:|---|
| `npm --prefix web run typecheck` | `0` | Clean (`tsc -b`) |
| `npm --prefix web run lint` | `0` | Clean (`eslint .`, 0 errors) |
| `npm --prefix web run test -- MerchantOwnersSection` | `0` | **`6 / 6 passed`** (`173ms`) |
| `npm --prefix web run build` | `0` | **`✓ built in 1.62s`** |
| `PLAYWRIGHT_BASE_URL=https://127.0.0.1:4173 npm --prefix web run e2e -- e2e/merchant-owners.spec.ts` (`task-2073`, HTTPS Vite dev server) | `0` | **`3 passed (12.8s)`** |
| `git diff --check` | `0` | Clean |

---

## 5. Independent Review Findings (`ADR-020` & `ADR-021`)

- Equal ownership preserved (no Primary/Secondary Owner hierarchy in API, DB, or UI).
- `MerchantDashboardPage` mounts `MerchantOwnersSection` with `key={\`owners:${slug}\`}`, preventing stale cross-store UI state.
- `MerchantOwnersSection` uses `reloadTick`/`settledKey` + `AbortController` + `cancelled` guard (RF-16), passing `react-hooks/set-state-in-effect` locally and in CI.
- Retired `/api/platform/stores/{id}/merchant-owner` remains unconditionally `410 Gone` (`Cache-Control: no-store`, `LEGACY_DIRECT_OWNER_CREATION_DISABLED`).
- Production CSP nonce guard confirmed intact (`vite preview` without server-injected `<meta name="csp-nonce">` throws as designed).
- No backend code or migrations were changed in this task.

---

## 6. Changed / Added Files (Local, Unstaged, Uncommitted)

- Added: `web/e2e/merchant-owners.spec.ts`
- Added: `doc/06-security/RF-STORE-OWNERSHIP-E2E-Closure-Post-RF16.md`

---

## 7. Remaining External Dependencies

- Completion of `Windows PowerShell 5.1 publish compatibility` job in CI run `#1246`.
- Live-backend Playwright E2E coverage for `/s/{slug}/merchant/owners` against seeded E2E host remains a future CI enhancement (current spec verifies browser flow with mocked routes, complementing the passing SQL Server integration tests).
- External approval and execution of `deploy/sql/apply-runtime-object-permissions.sql` before production traffic.
- Production Security Sign-off is **not** granted by this report.
