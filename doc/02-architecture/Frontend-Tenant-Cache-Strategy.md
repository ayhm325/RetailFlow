# Frontend Tenant Cache Strategy

**Status:** Proposed (`ADR-FE-004`); backend authorization remains authoritative.
**Verified Server Contracts:** [StoreResolutionEndpointFilter.cs](../../src/RetailFlow.Api/Catalog/StoreResolutionEndpointFilter.cs), [TenantClaimMatchEndpointFilter.cs](../../src/RetailFlow.Api/Merchant/MerchantEndpoints.cs#L812-L838), [AuthEndpoints.cs](../../src/RetailFlow.Api/Auth/AuthEndpoints.cs)

## 1. Verified Server-Side Tenant Isolation Semantics

1. `StoreResolutionEndpointFilter` resolves `{slug}` to an active store in `StoreRequestContext` (returning `404` if missing/inactive).
2. `TenantClaimMatchEndpointFilter` compares the authenticated user's `store_id` claim against `StoreRequestContext.StoreId`. If they do not match, the server logs `Audit: TenantBoundaryViolation`, increments `RetailFlowTelemetry.TenantBoundaryViolations`, and returns **`403 Forbidden`**.
3. **Store route navigation is NOT a tenant switch:** Navigating from `/stores/{slugA}` to `/stores/{slugB}` does **not** switch an authenticated Store A session into Store B. A Store A session cannot access protected Store B endpoints, and no multi-store account or silent tenant-swap endpoint exists.
4. **Required re-authentication for store change:** To operate as an authenticated user in Store B while holding a Store A session, the client must explicitly sign out (`POST /api/stores/{slugA}/auth/logout` with `X-CSRF: 1`) and authenticate in Store B (`POST /api/stores/{slugB}/auth/login`).
5. **Global `PlatformAdmin` isolation:** Platform administration uses `GET /api/platform/auth/me` (`StoreId = null`, `Role = AppRole.PlatformAdmin`) and `/api/platform/*` endpoints; it is completely separate from store-scoped authentication and must never share cache namespaces with store data.

## 2. Three Explicit Query-Cache Namespaces

| Namespace | Required Key Prefix | Contents | Isolation & Eviction Rules |
|---|---|---|---|
| **Store Public** | `['store-public', confirmedStoreId, resource, params]` | Store identity, delivery zones, public categories/products | Keyed by resolved `StoreId` + all query/filter/pagination params; never mixes Store A and Store B catalog views |
| **Store Private** | `['store-private', confirmedStoreId, userId, resource, params]` | `/auth/me`, cart, checkout, customer orders, merchant workspace | Scoped by **both** confirmed `StoreId` and `UserId`; purged on logout, `401`, identity change, or slug change with mismatched session |
| **PlatformAdmin Global** | `['platform-private', userId, resource, params]` | `/api/platform/auth/me`, `/api/platform/stores/*`, `/api/platform/users/*` | Separate `platform-private` namespace with `UserId`; purged on platform logout, `401`, or identity change |

*Note:* Route `{slug}` is navigation/context input only and must never be treated as authorization or used alone as the cache key for private data.

## 3. Cache Lifecycle & Cancellation

```mermaid
sequenceDiagram
  participant B as "Browser (React SPA)"
  participant API as "RetailFlow.Api"
  participant C as "Client Query Cache"
  B->>API: "GET /api/stores/{slugB}/auth/me (after route change from slugA)"
  alt "Valid Store B session"
    API-->>B: "200 AuthenticatedUserDto (UserId, StoreId=B)"
    B->>C: "Use ['store-private', B, UserId, ...]"
  else "403 TenantBoundaryViolation (Store A cookie on Store B)"
    API-->>B: "403 Forbidden"
    B->>C: "Cancel in-flight Store A requests and purge Store A private cache"
    B->>B: "Prompt explicit logout/re-login for Store B (never render Store A private data)"
  else "401 Unauthenticated / Expired"
    API-->>B: "401 Unauthorized"
    B->>C: "Cancel all private requests and purge private namespaces"
  end
```

### Mandatory Invariants
1. **Immediate cancellation on context transition:** Whenever `{slug}` changes, the user logs out, or `UserId`/`StoreId` changes, immediately cancel all in-flight private requests via `AbortSignal` so late responses from an obsolete context cannot populate the cache or UI.
2. **No stale private retention on `403` mismatch:** When navigating to Store B results in `403` because a Store A session is active, the client must **not** retain or render Store A private data in the Store B view; purge Store A private entries and offer explicit logout / Store B login. (By contrast, an ordinary same-store `403` on a specific forbidden action must not wipe the user's valid session.)
3. **No persistent browser storage for tenant caches:** Do not persist `store-private`, `platform-private`, or sensitive `store-public` caches to `localStorage`, `sessionStorage`, or IndexedDB.
4. **Scoped mutation invalidation:** Successful mutations invalidate only affected keys within the active confirmed namespace (`StoreId` + `UserId`).

*(TanStack Query is a candidate library, not yet approved; its query keys and `AbortSignal` support align with these invariants: [Query Keys](https://tanstack.com/query/latest/docs/framework/react/guides/query-keys), [Query Cancellation](https://tanstack.com/query/latest/docs/framework/react/guides/query-cancellation).)*
