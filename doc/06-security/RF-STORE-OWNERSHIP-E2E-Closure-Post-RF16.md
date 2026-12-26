# RF-STORE-OWNERSHIP — Browser E2E Verification & Engineering Closure (Post RF-16)

**Date:** `2026-12-26`
**Branch:** `feature/store-ownership-governance`
**Baseline HEAD:** `c7cf206ad0d8e7c3b87b62f9a6a67497e5b0b485` *(the mocked `merchant-owners.spec.ts` and initial closure report were committed and pushed in `c7cf206`; they are no longer unstaged or uncommitted).*
**Verdict:** **`CONDITIONALLY APPROVED`** *(live Product Host spec `merchant-owners-live.spec.ts` awaits CI execution after commit; external SQL permission script and Production Security Sign-off remain pending.)*

---

## 1. Baseline & CI Status Reconciliation

- **Previous CI run `#1246` (`51940533527`):** **Cancelled** due to the newer push (`c7cf206`) and concurrency policy — its incomplete Windows job is **not** treated as a pass.
- **Security and Supply Chain `#692` (`51941940518`):** **`success`** on `c7cf206`.
- **RetailFlow CI `#1247` (`51941940540`) on `c7cf206` (snapshot at RF-17 investigation):**
  - `Container Image Supply Chain & Trivy Gate`: **`success`**
  - `Backup Operations Security & Integrity Tests`: **`success`**
  - `Product Host Build, Unit & Spike Tests`: **`success`**
  - `Redis Integration (Redis 8 & SQL Server 2022)`: **`success`**
  - `Frontend Quality Gates (React / TypeScript)`: **`success`**
  - `Edge TLS, Nginx Runtime & Compose Validation`: **`success`**
  - `SQL Integration Shards 1/2/3`: `in_progress`
  - `Frontend Browser E2E & Axe-Core (Playwright Shards 1/3, 2/3, 3/3)`: `in_progress`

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

## 7. RF-17 — Live Product Host E2E for Equal Merchant Ownership

### 7.1 Infrastructure & Test Data Changes (Minimal Scope)
- **`tests/RetailFlow.E2E.Seeder/Program.cs`:** Added optional, backward-compatible second equal `MerchantOwner` on Store A when `E2E_MERCHANT_PEER_EMAIL` and `E2E_MERCHANT_PEER_PASSWORD` are provided together. Zero owner hierarchy; Store B (`olive`) remains a separate tenant with no Store B owner seeded. `E2EDatabaseGuard` untouched.
- **`.github/workflows/ci.yml`:** In `frontend-e2e` job, generates ephemeral `MERCH_PEER_PW`, masks it via `::add-mask::`, exports `E2E_MERCHANT_PEER_EMAIL=merchant-peer-e2e@cedar.test` and `E2E_MERCHANT_PEER_PASSWORD`, and adds `E2E_MERCHANT_PEER_PASSWORD` to the diagnostic sanitizer list. Existing `npx playwright test --shard=${{ matrix.shard }}/3` discovers `merchant-owners-live.spec.ts` automatically.
- **`web/e2e/merchant-owners.spec.ts` (Mocked UI Layer — kept intact):** Fixed the `RAW_SECRET_SENTINEL` finding by injecting `protectedDeliveryToken: RAW_SECRET_SENTINEL` into the mocked invitation fixture so verifying its absence from DOM/URL/console is meaningful.
- **`web/e2e/merchant-owners-live.spec.ts` (Live Product Host Layer — zero `page.route()`):**
  - Uses real HTTPS login + MFA verification + shared file-locked TOTP step reservation (`rf-e2e-merchant-totp-${TOTP_STEP_ID}.txt`) compatible with `merchant-operations.spec.ts` so parallel tests never collide on `LastUsedTotpTimeStep`.
  - **C-01:** Real `GET /merchant/owners` + `GET /merchant/owner-invitations`; verifies both Store A owners and zero `Primary Owner`/`Secondary Owner` hierarchy.
  - **C-02:** Real `POST /merchant/owner-invitations` with fresh TOTP (`201 Created`, `Pending`). Note: `Email:RequireConfiguredInProduction=false` bypasses startup validation only (does **not** disable `EmailOutboxBackgroundService`); `SmtpEmailSender` fails closed before any network call when SMTP is unconfigured, with bounded outbox retries and zero external email or token logging.
  - **C-03:** Real UI resend (fresh TOTP, `200 OK`, non-decreasing `expiresAtUtc`) and UI revoke (no TOTP, `204 No Content`), verified via fresh `GET` read (`status === 'Revoked'`).
  - **C-04:** Real UI peer owner deactivate (`204`, fresh `GET` shows `isActive === false`) and UI reactivate in `finally` (`204`, fresh `GET` shows `isActive === true`).
  - **C-05:** Authenticated API check for **`self_deactivation_blocked`** (`409 Conflict`). Transactional `last_active_owner_blocked` race safety remains proven by backend SQL integration tests (`MerchantOwnershipLifecycleTests.D02_*`).
  - **C-06:** Real cross-store isolation (`Store A` session → `Store B` `/merchant/owners` and `/merchant/owner-invitations` return `403`/`404` with zero Store A/B leakage).
  - **C-07:** Recursive case-insensitive JSON key check matching `/(token|secret|password|credential|securitystamp|authenticatorkey|hash)/i` across all API responses.
  - See [`RF-18-Independent-Review-and-Live-E2E-Hardening.md`](./RF-18-Independent-Review-and-Live-E2E-Hardening.md) for the full RF-18 hardening details (`IdentityResult` check in seeder, lock-safe TOTP reservation, and CI `#1248` status).

### 7.2 RF-17 Local Verification Results (Distinct from Mocked vs Live CI)

| Command | Exit | Result |
|---|---:|---|
| `dotnet build tests/RetailFlow.E2E.Seeder/RetailFlow.E2E.Seeder.csproj -c Release --no-restore` | `0` | `0 Error(s)` (`1 Warning(s)` pre-existing MSB3277) |
| `dotnet run --project tests/RetailFlow.E2E.Seeder/RetailFlow.E2E.Seeder.csproj -c Release --no-build -- --self-test` | `0` | **`E2E seeder self-tests passed (9/9).`** |
| `npm --prefix web run typecheck` | `0` | Clean (`tsc -b`) |
| `npm --prefix web run lint` | `0` | Clean (`eslint .`) |
| `npm --prefix web run test -- MerchantOwnersSection` | `0` | **`6 / 6 passed`** (`193ms`) |
| `npm --prefix web run build` | `0` | **`✓ built in 1.55s`** |
| `PLAYWRIGHT_BASE_URL=https://127.0.0.1:4173 npm --prefix web run e2e -- e2e/merchant-owners.spec.ts` | `0` | **`3 passed (15.2s)`** *(mocked layer with sentinel injection)* |
| `git diff --check` | `0` | Clean |

*`web/e2e/merchant-owners-live.spec.ts` was **not** executed locally because it requires the live CI Product Host + SQL Server 2022 + Redis 8 TLS stack.*

### 7.3 Remaining External Dependencies & Limitations
- Commit & push of RF-17 changes so GitHub Actions executes `merchant-owners-live.spec.ts` across the Playwright shards against the real Product Host.
- External approval and execution of `deploy/sql/apply-runtime-object-permissions.sql` before production traffic.
- Production Security Sign-off is **not** granted by this report.
