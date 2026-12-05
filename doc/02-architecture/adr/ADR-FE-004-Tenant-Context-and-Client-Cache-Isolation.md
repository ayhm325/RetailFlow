# ADR-FE-004: Tenant Context and Client Cache Isolation

**Status:** Proposed — Owner Approval Required
**Decision:** Separate client cache into three explicit namespaces (`store-public` keyed by confirmed `StoreId`, `store-private` keyed by confirmed `StoreId` + `UserId`, and `platform-private` keyed by `UserId` from `/api/platform/auth/me`). Treat store route navigation (`slugA -> slugB`) strictly as navigation, not an authenticated tenant switch: cancel in-flight obsolete requests, purge mismatched store private cache immediately (never retaining Store A private data on a `403` mismatch), and require explicit logout + re-login to authenticate in another store. Never persist tenant-scoped caches in browser storage.
**Context/evidence:** `ADR-003`, `StoreResolutionEndpointFilter`, `TenantClaimMatchEndpointFilter` (`403 Forbidden` on `store_id` mismatch), `AuthEndpoints` (`/api/stores/{slug}/auth/me` and `/api/platform/auth/me`), and [Frontend-Tenant-Cache-Strategy.md](../Frontend-Tenant-Cache-Strategy.md).
**Alternatives rejected:** Slug-only keys; silent cross-store session switching (unsupported by backend); persistent `localStorage`/`IndexedDB` tenant caches.
**Consequences:** Server authorization remains unchanged; requires Playwright E2E tests for Store A -> Store B transitions, `403` mismatch cleanup, late-response cancellation, and `PlatformAdmin` namespace isolation.
