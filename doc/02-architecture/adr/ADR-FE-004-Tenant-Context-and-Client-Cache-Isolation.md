# ADR-FE-004: Tenant Context and Client Cache Isolation

**Status:** Proposed — Owner Approval Required

**Decision:** Separate client cache into three explicit namespaces: `store-public` (`['store-public', normalizedStoreSlug, ...]`, because `PublicStoreIdentityDto` does not expose `StoreId`), `store-private` (`['store-private', confirmedStoreId, userId, ...]`, only after Store `/auth/me` returns `UserId` and `StoreId`), and `platform-private` (`['platform-private', userId, ...]`, only after Platform `/auth/me` returns `UserId` and `MfaEnrolled`, with no `StoreId`). Cancel in-flight private requests and purge `store-private` immediately on store route change. Because `TenantClaimMatchEndpointFilter` returns `403 Forbidden` without a machine-readable mismatch error code and `LogoutAsync` is store-scoped, adopt Option A (a non-sensitive `storeSlug` navigation hint for targeted store logout) with Option B (manual recovery UX) as fallback for MVP, deferring any global logout endpoint (Option C) to explicit owner approval. Never persist sensitive tenant caches in browser storage, and never clear a valid same-store session on an ordinary same-store `403`.

**Context/evidence:** `ADR-003`, `PublicCatalogEndpoints` (`PublicStoreIdentityDto`), `StoreResolutionEndpointFilter`, `TenantClaimMatchEndpointFilter`, `AuthEndpoints` (`GetCurrentUserAsync`, `GetCurrentPlatformAdminAsync`, `LoginStoreUserAsync`, `LogoutAsync`), and [Frontend-Tenant-Cache-Strategy.md](../Frontend-Tenant-Cache-Strategy.md).

**Alternatives rejected:** Assuming `StoreId` in `PublicStoreIdentityDto`; assuming `StoreId` or `MfaRequiredForPlatformAccess` on `/auth/me` where absent; silent cross-store session switching; persistent `localStorage`/`IndexedDB` tenant caches.

**Consequences:** Server authorization remains unchanged; requires Playwright E2E tests for Store A -> Store B transitions, direct reload on Store B, `409` active-session login recovery, Option A/B logout recovery, and ordinary same-store `403` retention.
