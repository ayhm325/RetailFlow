# Frontend Tenant Cache Strategy

**Status:** `PROPOSED` (`ADR-FE-004`); backend authorization remains authoritative.
**Official References:** [Frontend-Official-Documentation-Register.md](../11-references/Frontend-Official-Documentation-Register.md) (`REF-B-10`, `REF-B-14`, `REF-B-17`)
**Traceability:** [Frontend-Standards-Traceability-Matrix.md](../09-traceability/Frontend-Standards-Traceability-Matrix.md) (`FE-REQ-06`)

**Verified Server Contracts:**
- [StoreResolutionEndpointFilter.cs](../../src/RetailFlow.Api/Catalog/StoreResolutionEndpointFilter.cs)
- [TenantClaimMatchEndpointFilter.cs](../../src/RetailFlow.Api/Merchant/MerchantEndpoints.cs#L812-L838)
- [AuthEndpoints.cs](../../src/RetailFlow.Api/Auth/AuthEndpoints.cs#L198-L320) (`LoginStoreUserAsync`, `LogoutAsync`, `GetCurrentUserAsync`, `GetCurrentPlatformAdminAsync`)
- [CatalogContracts.cs](../../src/RetailFlow.Application/Catalog/CatalogContracts.cs#L5-L16) (`PublicStoreIdentityDto`)

---

## 1. Verified Identity & Public Store Contracts

1. **`GET /api/stores/{slug}` (`PublicStoreIdentityDto`):** Returns `StoreName`, `StoreSlug`, `StoreType`, `CurrencyCode`, `LogoUrl`, `PrimaryColor`, `ContactEmail`, `ContactPhone`, `DeliveryEnabled`, `PickupEnabled`, and `PublicAddress`. It does **not** expose `StoreId`. Anonymous storefront views cannot assume `confirmedStoreId` is available before authentication.
2. **`GET /api/stores/{slug}/auth/me` (`GetCurrentUserAsync`):** Returns `{ UserId, StoreId, Email, DisplayName, Role }`. It does **not** return `MfaRequiredForPlatformAccess`.
3. **`GET /api/platform/auth/me` (`GetCurrentPlatformAdminAsync`):** Returns `{ UserId, Email, DisplayName, Role, MfaEnrolled }` (where `MfaEnrolled` is the `"mfa_enrolled"` claim string). It does **not** return `StoreId` or `MfaRequiredForPlatformAccess`.
4. **`POST /api/stores/{slug}/auth/login` (`LoginStoreUserAsync`):** Returns `AuthenticatedUserDto` on success, or **`409 Conflict`** (`"Active session exists"`) if `httpContext.User.Identity?.IsAuthenticated == true`.
5. **`POST /api/stores/{slug}/auth/logout` (`LogoutAsync`):** Protected by `RequireAuthorization()` and `TenantClaimMatchEndpointFilter`, so it can only be invoked by a session whose `store_id` claim matches `{slug}`.

---

## 2. Three Explicit Query-Cache Namespaces

| Namespace | Required Key Prefix (`MUST`) | Contents | Isolation & Eviction Rules (`MUST`) |
|---|---|---|---|
| **Store Public** | `['store-public', normalizedStoreSlug, resource, params]` | Store identity (`PublicStoreIdentityDto`), delivery zones, public categories/products | Keyed by canonical normalized `storeSlug` + all query/filter/pagination params (`StoreId` is absent from public DTOs); never treated as authorization |
| **Store Private** | `['store-private', confirmedStoreId, userId, resource, params]` | Store `/auth/me`, cart, checkout, customer orders, merchant workspace | Created **only** after Store `/auth/me` confirms `StoreId` and `UserId`; purged on logout, `401`, identity change, or route change to another store |
| **PlatformAdmin Global** | `['platform-private', userId, resource, params]` | Platform `/auth/me`, `/api/platform/stores/*`, `/api/platform/users/*` | Created **only** after Platform `/auth/me` confirms `UserId` (no `StoreId`); purged on platform logout, `401`, or identity change |

---

## 3. Generic `403` vs Tenant Mismatch & Store Logout Recovery

`TenantClaimMatchEndpointFilter` returns `TypedResults.Forbid()` (`403 Forbidden`) and logs `Audit: TenantBoundaryViolation` server-side — **it does not emit a response-level machine-readable error code**. Therefore:
- The frontend **MUST NOT** assume it can detect a tenant mismatch from a response `code` that the backend does not return.
- **On any store route change (`slugA -> slugB`):** The frontend **MUST** immediately cancel in-flight `store-private` requests (`AbortController`) and purge `store-private` cache entries for Store A **before** rendering Store B's protected views.
- **Generic same-store `403`:** If the user has a valid confirmed session in Store A and receives `403` on a forbidden action within Store A (e.g., Customer calling a Merchant route), the frontend **SHOULD** show an access-denied message and **MUST NOT** automatically destroy the valid session.

### Store Logout Recovery Options (Store A Session Opening Store B Directly)
Because `LoginStoreUserAsync` returns `409 Conflict` when an active cookie exists and `LogoutAsync` is store-scoped (`TenantClaimMatchEndpointFilter`), a browser holding a Store A cookie that reloads or navigates directly to Store B encounters `403` on `/api/stores/{slugB}/auth/me` (or `409` on `/api/stores/{slugB}/auth/login`).

| Option | Mechanism | Usability & Limitations | Security & Compatibility |
|---|---|---|---|
| **Option A — Non-sensitive session navigation hint *(`PROPOSED` MVP)*** | Store the last authenticated `storeSlug` in `sessionStorage` / in-memory state solely as an untrusted navigation hint | Allows the SPA to offer a one-click "Sign out of Store A" button targeting `POST /api/stores/{hintedSlug}/auth/logout` with `X-CSRF: 1`; falls back to Option B if tab storage is empty | Never treated as a credential or authorization input; fully compatible with existing backend endpoints without server changes |
| **Option B — Manual recovery UX *(`MUST` Required Fallback)*** | Clear recovery prompt instructing the user to return to their signed-in store to log out before signing into Store B | Always works even in a fresh tab or cleared `sessionStorage`, though requires manual user navigation | Zero backend or storage assumptions |
| **Option C — Backend global logout endpoint *(`DEFERRED`)*** | Add an unscoped `POST /api/auth/logout` endpoint on Product Host | Eliminates missing-hint edge cases across tabs | Requires backend code change, security review, and owner approval; **not** authorized in this documentation package |

```mermaid
sequenceDiagram
  participant B as "Browser (React SPA)"
  participant API as "RetailFlow.Api"
  participant C as "Client Query Cache"
  B->>API: "GET /api/stores/{slugB}/auth/me (after route change from slugA)"
  alt "200 Valid Store B Session"
    API-->>B: "200 { UserId, StoreId=B, Email, DisplayName, Role }"
    B->>C: "Use ['store-private', B, UserId, ...]"
  else "403 Forbidden (Store A cookie on Store B)"
    API-->>B: "403 Forbidden (no machine-readable mismatch code)"
    B->>C: "Cancel in-flight Store A requests and purge store-private cache"
    B->>B: "Use Option A hint (logout Store A) or Option B manual recovery UX"
  else "401 Unauthenticated / Expired"
    API-->>B: "401 Unauthorized"
    B->>C: "Cancel all private requests and purge store-private / platform-private"
  end
```

### Mandatory Invariants
1. **`MUST`:** Never persist `store-private`, `platform-private`, or sensitive data in `localStorage`, `sessionStorage`, or IndexedDB (only the non-sensitive `storeSlug` navigation hint in Option A is permitted in `sessionStorage`).
2. **`MUST`:** Never render Store A private data on Store B after a `403` or `409`.
3. **`MUST`:** Never treat `storeSlug` as an authorization control.

---

## 4. Required Future Playwright Recovery Scenarios *(`PROPOSED` — Not Yet Implemented)*
1. Login to Store A (`POST /api/stores/{slugA}/auth/login`).
2. Navigate to Store B (`{slugB}`) and verify Store A private data is immediately cancelled and purged.
3. Reload directly on Store B while holding Store A's `__Host-RetailFlow.Session` cookie.
4. Attempt Store B login while Store A session exists (`409 Conflict` handling).
5. Recover via Option A (or Option B fallback) and log out of Store A (`POST /api/stores/{slugA}/auth/logout` -> `204`).
6. Authenticate into Store B (`POST /api/stores/{slugB}/auth/login` -> `200`).
7. Verify zero Store A private data remains visible or cached.
8. Verify an ordinary same-store authorization `403` does **not** destroy a valid same-store session.

*(TanStack Query is a candidate library, not yet approved: [Query Keys](https://tanstack.com/query/latest/docs/framework/react/guides/query-keys), [Query Cancellation](https://tanstack.com/query/latest/docs/framework/react/guides/query-cancellation).)*
