# Platform Administration & Merchant Owner Onboarding Reference

**Scope:** `WP-01`–`WP-08` (Platform Read Operations, Merchant Owner Invitation & Account Lifecycle, Platform Admin Frontend, API Contract Unification, CI Stabilization).

## 1. Platform Read Endpoints (`WP-02`, `PlatformAdminEndpoints.cs`)

All endpoints require `PlatformAdmin` authorization (`__Host-RetailFlow.Session` + `RequireAuthorization("PlatformAdmin")`) and `Cache-Control: no-store`.

| Endpoint | Response DTO | Notes |
|---|---|---|
| `GET /api/platform/overview` | `PlatformOverviewDto` | Authoritative SQL counts (`TotalStores`, `ActiveStores`, `PendingApprovalStores`, `SuspendedStores`, `RejectedStores`, `TotalProducts`, `StoresWithoutActiveMerchantOwner`, `PendingInvitations`). |
| `GET /api/platform/stores` | `PagedPlatformStoresDto` | Bounded pagination (`page >= 1`, `pageSize` in `1..50`), search (`Name`, `Slug`, `Id`, `MerchantOwner` email), `status`/`storeType` filters, deterministic sorting (`created_desc`, `created_asc`, `name_asc`, `name_desc`, `status_asc`). |
| `GET /api/platform/stores/{storeId:guid}` | `PlatformStoreDetailsDto` | Full store metadata, settings, counts, associated `MerchantOwner` accounts, and invitations. Never exposes `PasswordHash`, `SecurityStamp`, `TokenHash`, or `ProtectedDeliveryToken`. |
| `GET /api/platform/stores/{storeId:guid}/merchants` | `PlatformMerchantAccountDto[]` | Store-scoped `MerchantOwner` accounts (`UserId`, `DisplayName`, `Email`, `IsActive`, `EmailConfirmed`, `MfaEnrollmentStatus`, `CreatedAtUtc`). |
| `GET /api/platform/stores/{storeId:guid}/invitations` | `PlatformMerchantInvitationDto[]` | Store-scoped invitations (`Pending`, `Accepted`, `Expired`, `Revoked`). |

## 2. Merchant Invitation Lifecycle (`WP-03`, `MerchantInvitation.cs`, `AuthService.cs`)

- **Creation (`POST /api/platform/stores/{storeId:guid}/invitations`):**
  - Requires `Store.Status == StoreStatus.Active`.
  - Rejects duplicate store email accounts or active `Pending` invitations (`409 Conflict`, enforced in SQL via `UX_MerchantInvitations_StoreId_NormalizedEmail_Pending`).
  - Generates 32-byte CSPRNG token (`WebEncoders.Base64UrlEncode`), stores `SHA256` hash (`TokenHash` `binary(32)`), and protects delivery token via `IDataProtectionProvider` (`RetailFlow.MerchantInvitation.Outbox.v1`) until `EmailOutboxProcessor` sends the email (`#token=` URL fragment, never query string) and clears `ProtectedDeliveryToken`.
- **Resend / Revoke (`POST .../resend`, `POST .../revoke`):**
  - Resend rotates `TokenHash` and invalidates prior outbox jobs via `SecurityStampHash`.
  - Revoke transitions `Pending` → `Revoked` and clears `ProtectedDeliveryToken`.
  - `RejectStoreAsync` automatically revokes all `Pending` invitations for the rejected store.
- **Acceptance (`POST /api/stores/{slug}/merchant/auth/accept-invitation`):**
  - Enforces `Store.Status == Active`, `Invitation.Status == Pending`, `ExpiresAtUtc > nowUtc`, and constant-time `CryptographicOperations.FixedTimeEquals` on `TokenHash`.
  - Server enforces `StoreId = invitation.StoreId` and `Role = AppRole.MerchantOwner` (never client-controlled).
  - Concurrent acceptance is guarded by SQL Server `RowVersion` inside `IsolationLevel.ReadCommitted` transaction.
  - Does not auto-issue a session cookie; merchant signs in via `/s/{slug}/auth`.
- **Legacy Path (`POST /api/platform/stores/{storeId:guid}/merchant-owner`):**
  - **Permanently retired in all deployable environments** (Development, Staging, Production) per `ADR-021 D-05`: unconditionally returns HTTP `410 Gone`, `Cache-Control: no-store`, and `code = "LEGACY_DIRECT_OWNER_CREATION_DISABLED"` without request-body binding. Use the approved `MerchantOwner` invitation workflow instead. Removed from frontend `platformApi`.

## Portal Boundary (OD-PORTAL-02 implementation)

Store-team invitation acceptance is hosted by the Merchant portal at `POST /api/stores/{slug}/merchant/auth/accept-invitation`. It is intentionally not exposed by the Storefront authentication group; the invitation page is served from the Merchant portal origin.

## 3. Verification Summary

- **Domain Unit Tests (`RetailFlow.Domain.UnitTests`):** `40 passed, 0 failed` (including `MerchantInvitationTests` 3/3).
- **SQL Server Integration Tests (`PlatformAdminAndInvitationTests`):** `3 passed, 0 failed` (`PlatformReadEndpoints_*`, `MerchantInvitation_FullLifecycle_*`, `LegacyDirectMerchantOwnerEndpoint_Returns410Gone_WhenDisabled`).
- **Frontend Gates (`web/`):** `tsc -b` (0 errors), `eslint .` (0 errors), `vitest run` (`23 files / 103 tests passed`), `vite build` (`639ms`).
- **Limitations:** Full Playwright E2E for the newly added `AcceptInvitationPage` + `PlatformAdminPage` authenticated flow and CI run completion on the latest commit remain to be executed after final push.
