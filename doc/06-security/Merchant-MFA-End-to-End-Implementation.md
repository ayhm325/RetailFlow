# Merchant MFA End-to-End Implementation

**Status:** Implemented & Verified Locally (SQL Server Integration + Frontend Unit/Build; Live Browser E2E spec authored; pre-auth `X-CSRF: 1` & `IsSameOriginIfPresent` enforced on `/auth/mfa/enroll/setup` and `/auth/mfa/cancel` as of `2026-12-16`)
**Scope:** `MerchantOwner` mandatory TOTP MFA enrollment, login verification, recovery codes, pre-authentication challenge isolation, and explicit 401/403 error codes.

---

## 1. Root Cause Repaired

Previously:
- `PlatformSecurityOptions.RequireMerchantMfa` defaulted to `true` and the `MerchantOwner` policy required `mfa_enrolled="true"` and `amr="mfa"`.
- However, `AuthService.SignInCoreAsync` issued a full `__Host-RetailFlow.Session` cookie (`IdentityConstants.ApplicationScheme`) for unenrolled `MerchantOwner` accounts, `/api/stores/{slug}/auth/me` returned `200 OK`, and the React frontend had no Merchant MFA UI — causing all `/api/stores/{slug}/merchant/*` requests to fail with `403 Forbidden`, which `MerchantFeedbackBanners` rendered as a generic cross-tenant error.

## 2. Authentication Flow Diagram

```mermaid
flowchart TD
    A["Merchant submits Email + Password"] --> B["POST /api/stores/{slug}/auth/login"]
    B -->|Invalid / Locked / Inactive| C["401 Generic Invalid Credentials"]
    B -->|Password OK & TwoFactorEnabled=false| D["Create MfaChallenges row (mfa_enrollment)<br/>Set __Host-RetailFlow.MfaChallenge cookie<br/>NO SessionTicket / NO __Host-RetailFlow.Session"]
    B -->|Password OK & TwoFactorEnabled=true| E["Create MfaChallenges row (mfa_verification)<br/>Set __Host-RetailFlow.MfaChallenge cookie<br/>NO SessionTicket / NO __Host-RetailFlow.Session"]

    D --> F["Frontend: MerchantMfaFlow (Enrollment)"]
    F --> G["POST /auth/mfa/enroll/setup -> QR SVG + Manual Key"]
    G --> H["Merchant enters 6-digit TOTP"]
    H --> I["POST /auth/mfa/enroll/verify"]
    I -->|Valid TOTP| J["Atomic Consume MfaChallenge + Enable 2FA + SecurityStamp + 10 Recovery Codes + Issue __Host-RetailFlow.Session"]
    J --> K["Show Recovery Codes Once + Require Acknowledgment"]
    K --> L["Redirect to /s/{slug}/merchant/overview"]

    E --> M["Frontend: MerchantMfaFlow (Verification)"]
    M --> N["Merchant enters 6-digit TOTP or Single-Use Recovery Code"]
    N --> O["POST /auth/mfa/verify"]
    O -->|Valid| P["Atomic Consume MfaChallenge + Issue __Host-RetailFlow.Session"]
    P --> L
```

## 3. Pre-Authentication Challenge Security

- **Separate Cookie:** `__Host-RetailFlow.MfaChallenge` (`HttpOnly`, `Secure`, `SameSite=Strict`, `Path=/`), encrypted with `IDataProtectionProvider` (`RetailFlow.Api.Auth.MfaChallenge.v1`).
- **Server-Side Replay Protection:** Backed by `dbo.MfaChallenges` (`TokenHash` SHA-256 unique index, `UserId`, `StoreId`, `Purpose`, `ExpiresAtUtc` = 10 minutes, `ConsumedAtUtc`).
- **Atomic Single-Use Consumption:** Completion/verification atomically executes `UPDATE ... SET ConsumedAtUtc = @now WHERE Id = @id AND ConsumedAtUtc IS NULL AND ExpiresAtUtc > @now` inside a transaction.
- **Zero Session Leakage:** `SqlSessionTicketStore` (`dbo.SessionTickets`) only stores completed sessions. `RetailFlowCookieEvents.ValidatePrincipal` also rejects any legacy `MerchantOwner` session lacking `amr=mfa`.
- **Cross-Tenant Isolation:** Challenge cookies are bound to `StoreId`; visiting Store B does not destroy Store A's challenge cookie and never authorizes Store B.
- **CSRF & Rate Limiting:** All `/auth/mfa/*` endpoints enforce `X-CSRF: 1`, `Sec-Fetch-Site`, `Origin`/`Referer`, and `IAccountRateLimiter` (`mfa_setup`, `mfa_verify`).

## 4. Database Migration

- **Migration:** `AddMfaChallenges` (`src/RetailFlow.Infrastructure/Persistence/Migrations/*_AddMfaChallenges.cs`)
- **Table:** `dbo.MfaChallenges` with `PK_MfaChallenges`, `UX_MfaChallenges_TokenHash`, `IX_MfaChallenges_ExpiresAtUtc`, `IX_MfaChallenges_UserId_StoreId`, `FK_MfaChallenges_AspNetUsers_UserId` (`Cascade`), `FK_MfaChallenges_Stores_StoreId` (`NoAction`).

## 5. Explicit 401 / 403 Error Codes

`RetailFlowAuthorizationResultHandler` and `TenantClaimMatchEndpointFilter` emit RFC 9457 `ProblemDetails` with `code`:
- `AUTHENTICATION_REQUIRED` (401)
- `SESSION_INVALID` (401)
- `MFA_SETUP_REQUIRED` (403)
- `MFA_VERIFICATION_REQUIRED` (403)
- `TENANT_MISMATCH` (403)
- `FORBIDDEN` (403)
- `MFA_CHALLENGE_INVALID` / `MFA_SETUP_EXPIRED` / `MFA_INVALID_CODE` / `MFA_LOCKED_OUT`
