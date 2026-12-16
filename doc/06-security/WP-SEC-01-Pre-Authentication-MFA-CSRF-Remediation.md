# WP-SEC-01 — Pre-Authentication MFA CSRF Hardening

**Finding ID:** `SEC-MFA-CSRF-001`  
**Work Package:** `WP-SEC-01`  
**Status:** Implemented & Locally Verified (Independent Review & CI Run Pending)  
**Target Framework:** .NET 10 / ASP.NET Core 10  

---

## 1. Baseline Branch and Commit

- **Branch:** `feature/wp-host-01-react-publish-artifact`
- **Base HEAD SHA:** `b15fa46db6898122cc3c7f97a42ddf466245e01e`
- **`origin/main` SHA:** `b99b7f96c2f09b0fa2fd86bdf20185de28d27862`
- **Working Tree Before Task:** Clean (`git status --short` empty).

---

## 2. Confirmed Root Cause

In [ProductHostExtensions.cs](file:///c:/Users/ayhm3/source/RetailFlow/src/RetailFlow.Api/Hosting/ProductHostExtensions.cs#L448-L496), the custom CSRF middleware previously enforced `X-CSRF: 1` and `IsSameOriginIfPresent` only when:

```csharp
if (isUnsafeMethod && context.User.Identity?.IsAuthenticated == true)
```

During the pre-authentication Merchant MFA challenge flow, the user holds only `__Host-RetailFlow.MfaChallenge` (`HttpOnly`, `Secure`, `SameSite=Strict`, `Path=/`, DataProtection-encrypted, 10-minute lifetime) and has **no** `__Host-RetailFlow.Session`. Therefore `context.User.Identity?.IsAuthenticated` was `false`, causing the middleware to skip CSRF validation for all unsafe pre-authentication MFA endpoints.

While `SameSite=Strict` prevents cross-site cookie transmission in modern browsers, `SameSite` is scoped to the registrable site rather than the origin. An untrusted sibling subdomain (`Sec-Fetch-Site: same-site`) could submit a form `POST` to bodyless endpoints (`/mfa/cancel` or `/mfa/enroll/setup`) to cancel an active challenge or regenerate a pending authenticator key.

---

## 3. Actual Affected Endpoint Inventory

| Method & Route | State Change | Prior CSRF Middleware |
|---|---|---|
| `GET /api/stores/{slug}/auth/mfa/challenge` | Read-only status check | Safe method (exempt) |
| `POST /api/stores/{slug}/auth/mfa/enroll/setup` | Generates/replaces `ProtectedPendingAuthenticatorKey` | **Bypassed** (`IsAuthenticated == false`), no body required |
| `POST /api/stores/{slug}/auth/mfa/enroll/verify` | Enables 2FA, consumes challenge, issues session | **Bypassed** (`IsAuthenticated == false`), JSON body required |
| `POST /api/stores/{slug}/auth/mfa/verify` | Verifies TOTP/recovery, consumes challenge, issues session | **Bypassed** (`IsAuthenticated == false`), JSON body required |
| `POST /api/stores/{slug}/auth/mfa/cancel` | Consumes/invalidates `MfaChallenges` row, deletes cookie | **Bypassed** (`IsAuthenticated == false`), no body required |

Frontend verification ([client.ts](file:///c:/Users/ayhm3/source/RetailFlow/web/src/api/client.ts#L48-L58), [store-auth.api.ts](file:///c:/Users/ayhm3/source/RetailFlow/web/src/api/endpoints/store-auth.api.ts#L60-L92)) confirmed that the React SPA already sends `X-CSRF: 1` and `credentials: 'same-origin'` on all unsafe methods, so no frontend modification was required.

---

## 4. Official References Consulted

1. **OWASP Cross-Site Request Forgery Prevention Cheat Sheet:**  
   https://cheatsheetseries.owasp.org/cheatsheets/Cross-Site_Request_Forgery_Prevention_Cheat_Sheet.html  
   *(SameSite limitations vs. Same-Origin, Fetch Metadata `Sec-Fetch-Site`, Custom Request Headers, Origin/Referer validation, defense in depth).*
2. **Microsoft ASP.NET Core 10 Anti-Request-Forgery:**  
   https://learn.microsoft.com/en-us/aspnet/core/security/anti-request-forgery?view=aspnetcore-10.0
3. **OWASP CSRF Attack Overview:**  
   https://owasp.org/www-community/attacks/csrf

---

## 5. Engineering Decision

In [ProductHostExtensions.cs](file:///c:/Users/ayhm3/source/RetailFlow/src/RetailFlow.Api/Hosting/ProductHostExtensions.cs), the CSRF middleware was extended to enforce protection on unsafe pre-authentication MFA requests marked explicitly with `PreAuthMfaCsrfMetadata` (`context.GetEndpoint()?.Metadata.GetMetadata<PreAuthMfaCsrfMetadata>() is not null`) on the four unsafe MFA endpoints in [AuthEndpoints.cs](file:///c:/Users/ayhm3/source/RetailFlow/src/RetailFlow.Api/Auth/AuthEndpoints.cs#L105-L119) regardless of `IsAuthenticated` (avoiding both substring path matching and over-broad `Path=/` cookie triggers on unrelated endpoints):

1. **Custom Header (`X-CSRF: 1`):** Prevents simple HTML `<form>` submissions (browsers cannot set custom headers cross-origin or via forms without CORS preflight). Note: `X-CSRF: 1` is a CORS-preflight/non-simple-request barrier, **not** a cryptographic secret.
2. **Strict Same-Origin & Fetch Metadata (`IsStrictSameOriginRequest`):**
   - If `Sec-Fetch-Site` is present: **only** `"same-origin"` is accepted (`same-site`, `cross-site`, `none`, and unknown values are rejected with `403 Forbidden`). If `Origin`/`Referer` is also present, it must match the request scheme, host, and port.
   - If `Sec-Fetch-Site` is absent (older browser / non-Fetch-Metadata client fallback): an explicit `Origin` or `Referer` matching the request scheme, host, and port is **required**.
   - Missing `Origin`, `Referer`, and `Sec-Fetch-Site` together, as well as `Origin: null` (opaque origin) and foreign origins, are **rejected with `403 Forbidden`**.
3. **Safe Methods:** `GET /api/stores/{slug}/auth/mfa/challenge` remains read-only and exempt from state-changing CSRF checks.

---

## 6. Files Modified

- `src/RetailFlow.Api/Hosting/ProductHostExtensions.cs` (strict pre-auth MFA CSRF enforcement + `IsPreAuthMfaCsrfTarget` via `PreAuthMfaCsrfMetadata` / `IsStrictSameOriginRequest` / `GetOriginOrReferer` / `MatchesRequestOrigin`)
- `src/RetailFlow.Api/Auth/AuthEndpoints.cs` (`PreAuthMfaCsrfMetadata` on the 4 unsafe pre-auth MFA endpoints)
- `tests/RetailFlow.Api.IntegrationTests/MerchantMfaEndToEndTests.cs` (added `MerchantMfa_PreAuthEndpoints_EnforceStrictSameOriginCsrf_AndPreserveChallengeState` including `/auth/login` non-interference assertion + `Origin` header on test client)
- `tests/RetailFlow.Api.IntegrationTests/PlatformAdminMfaHardeningTests.cs` (added `Origin` header to test clients modeling browser `fetch()`)
- `tests/RetailFlow.Api.IntegrationTests/AuthorizationAndTenantIsolationTests.cs` (added `Origin` header to `CreateCookieClient`)
- `tests/RetailFlow.Api.IntegrationTests/InventoryAdjustmentTests.cs` (added `Origin` header to `raceClient`)
- `tests/RetailFlow.Api.IntegrationTests/OrderLifecycleConflictTests.cs` (added `Origin` header to `raceMerchantClient`)

---

## 7. Test Scenarios Covered

`MerchantMfa_PreAuthEndpoints_EnforceStrictSameOriginCsrf_AndPreserveChallengeState` verifies across all four unsafe endpoints (`POST /mfa/enroll/setup`, `POST /mfa/enroll/verify`, `POST /mfa/verify`, `POST /mfa/cancel`):

1. Missing `X-CSRF` header → `403 Forbidden`.
2. Foreign `Origin` (`https://evil.example`) → `403 Forbidden`.
3. Opaque `Origin: null` → `403 Forbidden`.
4. Same-site sibling subdomain (`Sec-Fetch-Site: same-site` + `Origin: https://blog.example.com`) → `403 Forbidden`.
5. Cross-site Fetch Metadata (`Sec-Fetch-Site: cross-site`) → `403 Forbidden`.
6. Missing `Origin`, `Referer`, and `Sec-Fetch-Site` → `403 Forbidden`.
7. Missing `Sec-Fetch-Site` with valid same-origin `Origin` fallback → `200 OK`.
8. Absent challenge cookie with valid CSRF headers → `401 Unauthorized` (`MFA_CHALLENGE_INVALID`).
9. Legitimate same-origin request (`X-CSRF: 1` + `Origin` + `Sec-Fetch-Site: same-origin`) → `200 OK` / `204 NoContent`; `GET /mfa/challenge` succeeds without `X-CSRF`.
10. **Persisted DB state assertions:** Rejected `/mfa/cancel` does not consume `MfaChallenges`; rejected `/mfa/enroll/setup` does not replace `ProtectedPendingAuthenticatorKey`; rejected requests create zero `SessionTickets`.

---

## 8. RED Evidence (Before Fix)

Command:
```powershell
dotnet test tests\RetailFlow.Api.IntegrationTests\RetailFlow.Api.IntegrationTests.csproj -c Release --no-restore --filter "FullyQualifiedName~MerchantMfa_PreAuthEndpoints_EnforceStrictSameOriginCsrf_AndPreserveChallengeState"
```
Result (`Exit Code 1`):
```text
[xUnit.net 00:00:10.33] RetailFlow.Api.IntegrationTests.MerchantMfaEndToEndTests.MerchantMfa_PreAuthEndpoints_EnforceStrictSameOriginCsrf_AndPreserveChallengeState [FAIL]
Expected 403 Forbidden for MissingXCsrf on https://retail.example.com/api/stores/mmfa-74b0f63b/auth/mfa/enroll/setup, got 200 OK.
Failed! - Failed: 1, Passed: 0, Skipped: 0, Total: 1, Duration: 4 s
```

---

## 9. GREEN Evidence (After Fix)

Command:
```powershell
dotnet test tests\RetailFlow.Api.IntegrationTests\RetailFlow.Api.IntegrationTests.csproj -c Release --no-restore --filter "FullyQualifiedName~MerchantMfaEndToEndTests|FullyQualifiedName~PlatformAdminMfaHardeningTests|FullyQualifiedName~CookieSecurityHardeningTests"
```
Result (`Exit Code 0`):
```text
Passed! - Failed: 0, Passed: 14, Skipped: 0, Total: 14, Duration: 33 s
```

---

## 10. Regression Results

- **Release Build (`dotnet build src\RetailFlow.Api\RetailFlow.Api.csproj -c Release --no-restore`):** `Exit Code 0` (`0 Warning(s), 0 Error(s)`).
- **Full API Integration Suite (`dotnet test tests\RetailFlow.Api.IntegrationTests\RetailFlow.Api.IntegrationTests.csproj -c Release --no-build` on `(localdb)\MSSQLLocalDB`):**
  - **Passed:** `545`
  - **Failed:** `2` (both environmental/unrelated to WP-SEC-01):
    1. `PublishedArtifactIntegrationTests`: requires `RETAILFLOW_PUBLISH_DIRECTORY` from `scripts/publish-product.ps1` (excluded from CI shards via `scripts/ci-shard-filters.sh`).
    2. `EmailHardeningTests.TestC_DevelopmentWithoutSmtp_StartsAndSkipsSafely`: failed connecting to a configured local SMTP port (`SocketException: connection refused`), unrelated to CSRF middleware.
  - **Skipped:** `0`

---

## 11. Security Limitations & Status Breakdown

- **Implemented:** Server-side strict same-origin + Fetch Metadata + `X-CSRF: 1` enforcement on pre-authentication MFA endpoints in `ProductHostExtensions.cs`.
- **Tested:** SQL Server LocalDB integration tests (`14/14` focused MFA/cookie tests; `545/547` full suite with 2 unrelated environmental failures).
- **Not Tested:** Live browser Playwright E2E on Product Host (`Frontend Browser E2E & Axe-Core (Playwright)` remains conditionally `skipped` in `.github/workflows/ci.yml` when `PLAYWRIGHT_E2E_ENABLED != 'true'`).
- **Independently Verified:** Pending independent code review.
- **Still Open (Out of Scope for WP-SEC-01):**
  - **Finding B (`WP-SEC-02`):** `RetailFlowCookieEvents.cs` line 129 (`mfa_enrolled == "true"` check alongside `amr == "mfa"`), intentionally untouched per scope control.
  - Unauthenticated `/auth/login` endpoints continue to rely on `application/json` content-type binding rather than `X-CSRF: 1`.

---

## 12. Rollback Instructions

- **Database changes:** None.
- **Configuration changes:** None.
- **Rollback command (without discarding unrelated work):**
  ```powershell
  git checkout -- src/RetailFlow.Api/Hosting/ProductHostExtensions.cs tests/RetailFlow.Api.IntegrationTests/MerchantMfaEndToEndTests.cs tests/RetailFlow.Api.IntegrationTests/PlatformAdminMfaHardeningTests.cs tests/RetailFlow.Api.IntegrationTests/AuthorizationAndTenantIsolationTests.cs tests/RetailFlow.Api.IntegrationTests/InventoryAdjustmentTests.cs tests/RetailFlow.Api.IntegrationTests/OrderLifecycleConflictTests.cs
  ```
  And remove `doc/06-security/WP-SEC-01-Pre-Authentication-MFA-CSRF-Remediation.md`.

---

## 13. Final Status

**`WP-SEC-01` Complete — Ready for Independent Review.**
