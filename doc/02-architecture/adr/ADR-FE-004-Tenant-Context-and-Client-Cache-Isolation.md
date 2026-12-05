# ADR-FE-004: Tenant Context and Client Cache Isolation

**Status:** Proposed  
**Decision:** Confirm effective tenant/identity through `/auth/me`; prefix every scoped cache key with confirmed StoreId; cancel/remove scoped cache on store, identity, logout, or session transition.  
**Context/evidence:** ADR-003, `StoreResolutionEndpointFilter`, `TenantClaimMatchEndpointFilter`.  
**Alternatives rejected:** slug-only keys or persistent tenant cache.  
**Consequences:** server authorization is unchanged; requires transition and cross-store E2E tests.

