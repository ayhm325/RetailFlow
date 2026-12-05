# Frontend Tenant Cache Strategy

**Status:** Proposed; backend authorization remains authoritative.

The active store is resolved server-side from `{slug}` by `StoreResolutionEndpointFilter` and placed in `StoreRequestContext`. `TenantClaimMatchEndpointFilter` rejects a mismatched authenticated store claim. `/api/stores/{slug}/auth/me` returns the authenticated `StoreId` and identity after those checks. The route slug is navigation/context input only, never an authorization credential.

## Cache lifecycle

```mermaid
sequenceDiagram
  Browser->>API: GET /api/stores/{slug}/auth/me
  API-->>Browser: authoritative StoreId + identity, or 401/403
  Browser->>Cache: key ['store', StoreId, resource, parameters]
  Browser->>Browser: slug/account change
  Browser->>Cache: cancel old-store requests; remove old-store queries
  Browser->>API: resolve new /me before rendering protected data
  API-->>Browser: new identity or rejection
```

### Required invariants

1. Every store-scoped key begins with the server-confirmed `StoreId`, then resource and all query parameters.
2. On slug change, logout, 401, identity change, or store mismatch: cancel in-flight scoped requests, remove scoped queries, reset identity, and render a transition state until `/me` confirms the new context.
3. Mutations invalidate only the current confirmed store’s affected keys. A 401/403 never reuses cached prior-store data.
4. Do not persist tenant caches across browser sessions in the foundation package.

TanStack Query is a candidate, not approved. Its query keys must include every variable used by the query, and its `AbortSignal` can cancel obsolete fetches ([query keys](https://tanstack.com/query/latest/docs/framework/react/guides/query-keys), [cancellation](https://tanstack.com/query/latest/docs/framework/react/guides/query-cancellation)).

