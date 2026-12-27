# RF-18 — Independent Review, Live E2E Completion & Evidence Hardening

**Date:** `2026-12-26`
**Branch:** `feature/store-ownership-governance`
**Baseline Commit:** `86701f1d981924fc50a469b0b9052a823bf796fb` *(committed and pushed to `origin/feature/store-ownership-governance`)*
**Verdict:** **`CONDITIONALLY APPROVED`** *(CI `#1249` run `51943421506` is still in progress on `86701f1`; Security & Supply Chain `#694` succeeded; local `data-testid` & DTO allow-list hardening from RF-19 remains unstaged until Project Owner approval after `#1249` completes.)*

---

## 1. CI `#1249` (`51943421506`) on `86701f1` & Security `#694` (`51943421497`)

- **Security & Supply Chain `#694` (`51943421497`):** **`success`** on `86701f1`.
- **RetailFlow CI `#1249` (`51943421506`) on `86701f1`:** **`FAILED` (Playwright Shard 3/3)** — `Windows PowerShell 5.1 publish compatibility` was still `in_progress` at last check. **Do NOT treat CI `#1249` as passed.**
  - `success` (11 jobs): `Container Image Supply Chain & Trivy Gate`, `Edge TLS, Nginx Runtime & Compose Validation`, `Backup Operations Security & Integrity Tests`, `Product Host Build, Unit & Spike Tests`, `SQL Integration Shards 1/2/3`, `Frontend Quality Gates (React / TypeScript)`, `Redis Integration (Redis 8 & SQL Server 2022)`, `Playwright Shard 1/3`, `Playwright Shard 2/3`.
  - `failure`: **`Frontend Browser E2E & Axe-Core (Playwright Shard 3/3)`** — strict-mode violation at `web/e2e/merchant-owners-live.spec.ts:121`: `page.getByLabel(/Email|البريد الإلكتروني/)` matched both `#loginEmail` and `#regEmail` (`#loginPassword`/`#regPassword` had the same ambiguity). **C-01..C-07 did NOT execute in CI `#1249`.**
- **RF-20 / RF-21 Update (`2026-12-26`):** The RF-19 + RF-20 changes (`#loginEmail`, `#loginPassword`, `#verify-totp-0`, form-scoped submits, `data-testid` row selectors, DTO allowlists, and docs) are **committed and pushed** as `4f56cd5dfe48150767b616b023c49dd4dd319406` (`10 commits ahead, 0 behind origin/main`).
- **Security & Supply Chain `#695` (`51944926649`) on `4f56cd5`:** **`success`**.
- **RetailFlow CI `#1250` (`51944926595`) on `4f56cd5`:** **`in_progress`** at RF-21 inspection — `Playwright Shard 3/3` (`merchant-owners-live.spec.ts` `C-01..C-07`) is **`PENDING`** until CI `#1250` completes.
- *(Historical note: CI `#1248` (`51942681773`) was cancelled by push `86701f1`; CI `#1249` (`51943421506`) failed on Playwright Shard 3/3 before authentication.)*
- **RF-22 Dated Reconciliation (`2026-12-26`):**
  - Current HEAD: **`b99a96e1b00cee0ea50a5b9b7897395137faef94`** (`12 commits ahead, 0 behind origin/main`).
  - **CI `#1250` (`51944926595`, `4f56cd5`):** Login + MFA + `GET /merchant/owners` + `GET /merchant/owner-invitations` + DTO allowlist/recursive checks **executed against live Product Host**; **`Playwright Shard 3/3` failed at line 199** (`getByText('merchant-e2e@cedar.test')` matched 2 elements). **C-01 UI verification failed; C-02..C-07 did not execute.** Other unfinished jobs were cancelled by push `f33b097`.
  - **CI `#1251` (`51945710957`, `f33b097`):** `Playwright Shard 3/3` **`failure`** (same unpatched line 199); Redis 8, Product Host Build/Unit/Spike, Backup Ops, Frontend Quality Gates, Trivy, Edge TLS, and Playwright Shard 2/3 **`success`**; SQL Shards 1–3, Playwright Shard 1/3, Publish Artifact, and Windows PS 5.1 **`cancelled`** by push `b99a96e`.
  - **Security `#696` (`51945710943`, `f33b097`):** **`success`** (`Dependency Review (PR)` and `RetailFlow Security Gate` skipped on push-only run).
  - **Fix pushed in `b99a96e`:** Replaced `page.getByText(MERCHANT_EMAIL)` and `page.getByText(PEER_EMAIL)` with `page.getByTestId('owner-row-...')`. New CI run **`51946584237`** (`pending`) and Security run **`51946584231`** (`in_progress`) are queued/running on `b99a96e`. **Live `C-01..C-07` verification remains `PENDING`.**

---

## 2. Independent Findings & Hardening Applied

### A. Live Spec Converted to Real UI Interactions (`web/e2e/merchant-owners-live.spec.ts`)
- Previously, resend, revoke, deactivate, and reactivate used `page.request.post(...)`, bypassing the React buttons/inputs.
- **Fixed:** C-01 through C-04 now drive the **actual React UI buttons and inputs**, wait for the corresponding HTTP responses (`page.waitForResponse`), assert UI updates, **and** verify persisted state via a fresh `GET` read.
- `page.request` is now used strictly for:
  - Post-mutation persistence verification reads.
  - **C-05:** Authenticated API check for **`self_deactivation_blocked`** (`409 Conflict`).
  - **C-06:** Authenticated cross-store authorization checks (`Store A` session → `Store B` resources return `403`/`404`).

### B. C-05 Terminology Corrected
- C-05 verifies **`self_deactivation_blocked`**, **not** `last_active_owner_blocked`.
- Transactional last-active-owner protection and concurrent deactivation serialization remain proven by `MerchantOwnershipLifecycleTests.D02_LastActiveOwnerProtection_SerializesConcurrentDeactivationsViaAppLock`.

### C. Recursive Sensitive DTO Key Checks
- Replaced the fixed 6-key string check with a recursive case-insensitive property-name check matching `/(token|secret|password|credential|securitystamp|authenticatorkey|hash)/i` across all serialized API responses (zero false positives against `PlatformMerchantAccountDto` and `PlatformMerchantInvitationDto`).

### D. E2E Seeder `IdentityResult` Check (`tests/RetailFlow.E2E.Seeder/Program.cs`)
- `userManager.UpdateAsync(peerUser)` previously ignored its returned `IdentityResult`.
- **Fixed:** Now checks `peerUpdateResult.Succeeded` and throws a sanitized `InvalidOperationException` listing only error codes on failure. `E2EDatabaseGuard` remains untouched.

### E. Email Outbox Behavior (Verified from Source)
- Verified in `src/RetailFlow.Infrastructure/Identity/EmailDelivery.cs` and `src/RetailFlow.Api/Hosting/EmailOutboxBackgroundService.cs`:
  - `Email:RequireConfiguredInProduction=false` bypasses **startup validation only** — it does **not** disable `EmailOutboxBackgroundService`.
  - When SMTP host/credentials are unconfigured in Production (CI), `SmtpEmailSender.SendAsync` logs `"Email delivery failed because SMTP settings are missing or disabled in Production. Category=MerchantInvitation"` (no tokens or email addresses) and throws `InvalidOperationException` **before** opening any network connection.
  - The outbox processor retries up to its bounded retry limit (no unbounded retry loop) and sends **zero** external email. No speculative production configuration switch was added.

### F. TOTP Step Synchronization Hardened
- Previous `merchant-owners-live.spec.ts` slept **while holding the lock**, lacked stale-lock recovery, and lacked `0o600` permissions.
- **Fixed:** Now mirrors `merchant-operations.spec.ts` exactly: `0o600` lock & state files, stale-lock recovery after `120_000 ms`, `targetStep <= currentStep + 1` drift bound, and **releases the lock before sleeping**.

---

## 3. Verification Results (Local, Exit Codes & Counts)

| Command | Exit | Result |
|---|---:|---|
| `dotnet build tests/RetailFlow.E2E.Seeder/RetailFlow.E2E.Seeder.csproj -c Release --no-restore` | `0` | `0 Error(s)` (`1 Warning` pre-existing MSB3277) |
| `dotnet run --project tests/RetailFlow.E2E.Seeder/RetailFlow.E2E.Seeder.csproj -c Release --no-build -- --self-test` | `0` | **`E2E seeder self-tests passed (9/9).`** |
| `npm --prefix web run typecheck` | `0` | Clean (`tsc -b`) |
| `npm --prefix web run lint` | `0` | Clean (`eslint .`) |
| `npm --prefix web run test -- MerchantOwnersSection` | `0` | **`6 / 6 passed`** (`214ms`) |
| `npm --prefix web run build` | `0` | **`✓ built in 1.66s`** |
| `PLAYWRIGHT_BASE_URL=https://127.0.0.1:4173 npm --prefix web run e2e -- e2e/merchant-owners.spec.ts` | `0` | **`3 passed (13.3s)`** *(mocked UI layer)* |
| `git diff --check` | `0` | Clean |

*`web/e2e/merchant-owners-live.spec.ts` was **not** executed locally because it requires the live CI Product Host + SQL Server 2022 + Redis 8 TLS stack.*

---

## 4. Changed Files (Committed in `86701f1`)

- Modified: `tests/RetailFlow.E2E.Seeder/Program.cs`
- Modified: `web/e2e/merchant-owners-live.spec.ts`
- Modified: `doc/06-security/RF-STORE-OWNERSHIP-E2E-Closure-Post-RF16.md`
- Added: `doc/06-security/RF-18-Independent-Review-and-Live-E2E-Hardening.md`

*(Subsequent RF-19 locator `data-testid` & allowed-field DTO assertions are tracked separately in `doc/00-governance/RF-19-M0.5-M0.6-Reconciliation-and-M1-Entry-Readiness.md`.)*

---

## 5. Remaining External Dependencies & Limitations
- Completion and inspection of CI `#1248` Playwright shard reports for `a780ba4`.
- Re-running the hardened `merchant-owners-live.spec.ts` in CI after Project Owner approves committing/pushing RF-18.
- External approval and execution of `deploy/sql/apply-runtime-object-permissions.sql` before production traffic.
- Production Security Sign-off is **not** granted by this review.
