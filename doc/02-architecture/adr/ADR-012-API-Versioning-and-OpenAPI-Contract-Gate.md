# ADR-012: API Versioning Policy and OpenAPI Contract Gate

- **Status:** Proposed (Implemented Contract Gate in `OpenApiContractInventoryTests`)
- **Date:** 2026-12-16
- **Related Gaps:** `GAP-013`, `R-13`
- **Owner Decision Required:** Approve formal v1/v2 deprecation window before external third-party API consumers are onboarded.

---

## Context

RetailFlow exposes a unified `/openapi/v1.json` contract in Development and shares strict DTO contracts with the same-origin React SPA (`web/src/api/contracts.ts`). Silent removal of critical endpoints, HTTP method changes, or breaking schema changes could break storefront checkout, merchant operations, authentication, or webhook integrations.

## Decision

1. **Same-Origin `v1` Contract Stability:**
   - All existing `/api/stores/{slug}/...`, `/api/platform/...`, and `/api/webhooks/...` endpoints are governed under the `v1` contract.
   - Removing an existing route or changing its HTTP method/required fields without a migration window is prohibited.
2. **Automated OpenAPI Contract Gate (`OpenApiContractInventoryTests`):**
   - CI verifies `/openapi/v1.json` availability in Development and asserts the presence and HTTP methods of all critical Auth, MFA, Email Webhook, Storefront, Cart/Checkout, Merchant, and Platform endpoints.
3. **Future Versioned Breaking Changes (`v2`):**
   - Any non-additive breaking change for external consumers must be introduced under `/api/v2/...` with a documented deprecation notice in `doc/04-api/` (minimum 90 days recommended for external integrations).
4. **Production Exposure Boundary:**
   - `/openapi/v1.json` remains restricted to `Development` (`app.Environment.IsDevelopment()`), avoiding unauthenticated API surface enumeration in `Production`.

## Consequences

- **Positive:** Prevents accidental route or method regressions in CI while keeping Production attack surface minimal.
- **Trade-off:** New breaking routes require explicit test/contract updates.
