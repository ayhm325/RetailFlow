# RetailFlow Playwright E2E Authentication & Setup

> Never commit real credentials, TOTP secrets, cookies, or `storageState` files.

## 1. Environment Variables (Names Only)

Copy [`web/e2e/.env.example`](./.env.example) to an ignored local file (e.g. `web/e2e/.env.local`) or export them in your shell before running authenticated specs.

| Role | Required Variables | MFA Requirement |
| --- | --- | --- |
| Target URL | `PLAYWRIGHT_BASE_URL` (loopback default `https://localhost:56062`) | — |
| Store Slugs | `E2E_STORE_SLUG` (default `cedar` locally), `E2E_STORE_B_SLUG` | — |
| Customer | `E2E_CUSTOMER_EMAIL`, `E2E_CUSTOMER_PASSWORD` | No |
| Merchant | `E2E_MERCHANT_EMAIL`, `E2E_MERCHANT_PASSWORD`, `E2E_MERCHANT_TOTP_SECRET`, `E2E_STORE_B_SLUG` | **Yes (`TOTP`)** |
| Platform Admin | `E2E_PLATFORM_ADMIN_EMAIL`, `E2E_PLATFORM_ADMIN_PASSWORD`, `E2E_PLATFORM_ADMIN_TOTP_SECRET` | **Yes (`PlatformAdmin + TOTP`)** |

## 2. Session Isolation & Storage State

- Reusable fixtures live in [`auth-fixtures.ts`](./auth-fixtures.ts) (`anonContext`, `merchantContext`, `platformAdminContext`).
- Each role authenticates through the real UI login + TOTP flow using a `0o600` locked TOTP step file in `os.tmpdir()` so workers never reuse the same 30s code.
- Optional saved storage states write to ignored paths:
  - `web/e2e/.auth/merchant.json`
  - `web/e2e/.auth/platform-admin.json`
- Both `web/e2e/.auth/`, `web/playwright-report/`, and `.env.*` (except `.env.example`) are ignored in root `.gitignore`.

## 3. Running Tests

```powershell
# Config validation & TOTP reservation unit tests (no credentials required)
node --test web/e2e/e2e-env.test.ts web/e2e/auth-fixtures.test.ts

# Unauthenticated protected-route & RBAC readiness checks
# (Note: fails closed when CI=true and credentials are missing; skips locally without creds.)
$env:PLAYWRIGHT_BASE_URL="https://127.0.0.1:56062"
npm --prefix web exec playwright test -- --config web/playwright.config.ts web/e2e/rbac-readiness.spec.ts

# Full Merchant operations (requires E2E_MERCHANT_* env vars + live backend)
npm --prefix web exec playwright test -- --config web/playwright.config.ts web/e2e/merchant-operations.spec.ts
```

### Live Verification Notes (Phases 03.4.3.2.2 – 03.4.3.4)
- `authenticateMerchant` waits for `POST /api/stores/<slug>/auth/login` `200`, targets `#verify-totp-0`, reserves a fresh RFC 6238 code, and asserts `POST /auth/mfa/verify` `200`.
- `authenticatePlatformAdmin` asserts `POST /api/platform/auth/login` `200` and visibility of the Platform Administration Console heading (the SPA intentionally keeps `/platform/auth` in the URL).

## 4. Cleanup

```powershell
Remove-Item -Recurse -Force web/e2e/.auth, web/playwright-report, web/test-results -ErrorAction SilentlyContinue
```

See official Playwright docs: [Authentication](https://playwright.dev/docs/auth), [Fixtures](https://playwright.dev/docs/test-fixtures), and [CI](https://playwright.dev/docs/ci).
