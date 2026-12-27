# Equal Ownership Model — Architecture Audit (`RF-STORE-OWNERSHIP-05`)

**Task ID:** `RF-STORE-OWNERSHIP-05`  
**Baseline:** `feature/store-ownership-governance` @ `1207ed975d09dcd845be8a0ab8132eeb1d8d3eb5`  
**Authoritative Decision:** [`ADR-020`](../02-architecture/adr/ADR-020-Equal-Store-Ownership-Model.md) (`Accepted — Owner Approved, Option A, 2026-12-26`)  
**Tech Stack Verified:** .NET SDK `10.0.404`, ASP.NET Core / EF Core / Identity `10.0.16`, `StackExchange.Redis` `3.5.0`, Node `v24.22.1`, React `19.3.1`, TypeScript `5.9.3`, Vite `8.4.4`, Vitest `5.1.2`, Playwright `1.65.2`.

---

## 1. Current Architecture Summary
- **Ownership representation:** `AspNetUsers.StoreId` (`FK_AspNetUsers_Stores_StoreId`, `DeleteBehavior.Restrict`) + `IdentityRoleNames.MerchantOwner`.
- **No Primary Owner artifacts:** Zero occurrences of `StoreOwnership`, `PrimaryOwner`, `Primary Owner`, `Secondary Owner`, or `Co-Owner` in `src/` or `web/`. Only 1 synthetic `N'StoreOwnership'` string literal exists in `tests/RetailFlow.Api.IntegrationTests/PlatformAuditLogPermissionGateTests.cs:137` (committed Permission Gate probe; untouched).
- **Multiple equal owners supported by DB schema:** `UX_AspNetUsers_StoreId_NormalizedEmail` (`IdentityConfiguration.cs:31-35`) enforces email uniqueness per store — **not** one owner per store. `UX_MerchantInvitations_StoreId_NormalizedEmail_Pending` (`MerchantInvitationConfiguration.cs:85-88`) prevents duplicate pending invitations for the same `(StoreId, NormalizedEmail)`.
- **Authorization policy:** All merchant routes share `/api/stores/{slug}/merchant` (`MerchantEndpoints.cs:14-19`) with `.RequireAuthorization("MerchantOwner")` (`ProductHostExtensions.cs:129-137`), `StoreResolutionEndpointFilter`, and `TenantClaimMatchEndpointFilter`. Zero hierarchy, creation-order, or `InvitedByUserId` checks exist in authorization.

---

## 2. Paths to Become a `MerchantOwner`

| Path | Who Creates Account | `StoreId` Assignment | `MerchantOwner` Assignment | Validation |
|---|---|---|---|---|
| **Invitation acceptance** (`POST /api/stores/{slug}/auth/accept-invitation`) | Self-onboarding via invited email | Route `{slug}` resolved by `StoreResolutionEndpointFilter` + scoped token hash | `AuthService.AcceptMerchantInvitationAsync` (`AuthService.AdminAndInvitations.cs:614`) | Active store, SHA-256 + `FixedTimeEquals`, 72h expiry, `RowVersion` concurrency |
| **Legacy direct creation** (`POST /api/platform/stores/{storeId}/merchant-owner`) | `PlatformAdmin` (non-Production only; `410 Gone` in Production) | Route `{storeId}` | `AuthService.CreateMerchantOwnerAsync` (`AuthService.Registration.cs:189`) | Gap: skips `StoreStatus.Active` check, `EmailConfirmed = false`, no confirmation outbox |
| **Store creation** (`PlatformStoreService.CreateStoreAsync`) | `PlatformAdmin` | Creates `Store` (`PendingApproval`) + `StoreSettings` | None | Atomic single `SaveChangesAsync()` |
| **Customer registration** (`RegisterCustomerAsync`) | Anonymous | Active `{slug}` | Assigns `Customer` only (`:113`) | Never grants `MerchantOwner` |
| **Platform bootstrap** (`PlatformBootstrapHostedService`) | Startup | `StoreId = NULL` | Assigns `PlatformAdmin` only | Never grants `MerchantOwner` |

---

## 3. Ownership Lifecycle & `D-02` Review
- **Merchant-side ownership management gap:** Zero endpoints exist under `/api/stores/{slug}/merchant` (and zero UI sections in `MerchantDashboardPage.tsx:118-149`) for listing co-owners, inviting, resending/revoking invitations, or removing/deactivating owners. All such actions are currently **`PlatformAdmin`-only**.
- **Last-owner protection gap:** `DeactivateMerchantOwnerAsync` (`AuthService.AdminAndInvitations.cs:156-277`) does not block deactivating the last active `MerchantOwner` of an Active store (unlike `LastPlatformAdminBlocked` at `:434-447`).
- **Store closure / deletion gap:** No hard-delete, soft-delete, or archive endpoint exists. `StoreStatus` supports only `PendingApproval`, `Active`, `Suspended`, `Rejected`.
- **`D-02` Fresh TOTP review:** `TransferPrimaryOwnership` does not exist in `src/`. `VerifyStepUpCredentialsAsync` (`AuthService.Helpers.cs:27`) is invoked **only** for 2FA disable (`AuthService.TwoFactor.cs:171`) and 2FA replacement (`AuthService.TwoFactorReplacement.cs:41`). Clarifying which future equal-owner management actions require Fresh TOTP needs explicit owner approval.

---

## 4. Frontend Findings (`web/src/`)
- **No owner hierarchy in UI; no `StoreId` trust from local state:** Routes use `slug` (`/s/:slug/merchant/:section`), sessions resolve via `storeAuthApi.me(slug)`, and zero merchant components import `platformApi` or `/api/platform`.
- **Confirmed bug:** `web/src/features/merchant/components/MerchantFeedbackBanners.tsx:148-151` checks `error.code === 'MFA_SETUP_REQUIRED'` / `'MFA_VERIFICATION_REQUIRED'` / `'TENANT_MISMATCH'` case-sensitively, inconsistent with `web/src/api/error-messages.ts:147,160,164` (`error.code?.toLowerCase()`).
- **Display-only naming drift:** `primaryMerchantEmail` in `web/src/api/contracts/platform.ts:54` and `PlatformAdminStoreDirectoryCard.tsx:194-201`.
- **Scoped Platform RBAC note (`D-03`):** `PlatformAdminAccessCard.tsx:13-18` still lists `PlatformSuperAdmin`, `PlatformOperations`, `PlatformSupport`, `PlatformSecurity`.

---

## 5. Official References
- ASP.NET Core Authorization Overview: https://learn.microsoft.com/aspnet/core/security/authorization/
- Policy-Based Authorization: https://learn.microsoft.com/aspnet/core/security/authorization/policies
- ASP.NET Core Identity: https://learn.microsoft.com/aspnet/core/security/authentication/identity
- Minimal APIs Security: https://learn.microsoft.com/aspnet/core/fundamentals/minimal-apis/security
- EF Core Multi-Tenancy: https://learn.microsoft.com/ef/core/miscellaneous/multitenancy
- OWASP Authorization Cheat Sheet: https://cheatsheetseries.owasp.org/cheatsheets/Authorization_Cheat_Sheet.html
