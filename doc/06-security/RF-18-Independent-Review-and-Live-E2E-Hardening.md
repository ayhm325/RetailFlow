# RF-18 — Independent Review, Live E2E Completion & Evidence Hardening

**Date:** `2026-12-26`
**Branch:** `feature/store-ownership-governance`
**Baseline Commit:** `a780ba4dc4439dcd4164bebdaedd68becb3a02ec`
**Verdict:** **`CONDITIONALLY APPROVED`** *(All local hardening, seeder, lint, build, unit, and mocked E2E checks passed; live CI execution of the hardened `merchant-owners-live.spec.ts` awaits commit/push and CI completion.)*

---

## 1. CI `#1248` (`51942681773`) & Security `#693` (`51941940518` / `51942681735`)

- **Security & Supply Chain `#693` (`51942681735`):** **`success`** on `a780ba4`.
- **RetailFlow CI `#1248` (`51942681773`):** **`in_progress`** at last check (not claimed complete or passed).
  - Completed `success`: `Product Host Build, Unit & Spike Tests`, `Frontend Quality Gates (React / TypeScript)`, `Redis Integration (Redis 8 & SQL Server 2022)`, `Container Image Supply Chain & Trivy Gate`, `Edge TLS, Nginx Runtime & Compose Validation`.
  - `in_progress`: `Backup Operations Security & Integrity Tests` (conclusion `success` reported while finishing), `SQL Integration Shards 1/2/3`, `Frontend Browser E2E & Axe-Core (Playwright Shards 1/3, 2/3, 3/3)`.
- Because CI `#1248` was still running, no Git stage, commit, or push was performed.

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

## 4. Changed Files (Local, Unstaged, Uncommitted)

- Modified: `tests/RetailFlow.E2E.Seeder/Program.cs`
- Modified: `web/e2e/merchant-owners-live.spec.ts`
- Modified: `doc/06-security/RF-STORE-OWNERSHIP-E2E-Closure-Post-RF16.md`
- Added: `doc/06-security/RF-18-Independent-Review-and-Live-E2E-Hardening.md`

---

## 5. Remaining External Dependencies & Limitations
- Completion and inspection of CI `#1248` Playwright shard reports for `a780ba4`.
- Re-running the hardened `merchant-owners-live.spec.ts` in CI after Project Owner approves committing/pushing RF-18.
- External approval and execution of `deploy/sql/apply-runtime-object-permissions.sql` before production traffic.
- Production Security Sign-off is **not** granted by this review.
