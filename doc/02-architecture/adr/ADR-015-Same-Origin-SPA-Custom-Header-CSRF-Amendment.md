# ADR-015: Same-Origin SPA Custom-Header CSRF Amendment (Amends ADR-007)

**Status:** Proposed — Owner Approval Required *(Amends `ADR-007` Consequences & Risks)*
**Previous ID:** `ADR-010` *(renumbered 2026-12-22 to resolve collision with accepted `ADR-010-Brevo-Transactional-Email-Provider.md`)*
**Date:** 2026-12-05
**Source Verification:** `WP-FE-SEC-01` & `WP-FE-01A-R1` (`main @ 2c014d80092560b6f7960c52a1e8961866b55e24`)

## Context
Accepted [ADR-007](./ADR-007-Commercial-MVP-Same-Origin-React-and-COD.md) (2026-11-26) assumed that when the Same-Origin React SPA is added, `IAntiforgery` synchronizer tokens would be introduced alongside `__Host-RetailFlow.Session` (`SameSite=Lax`).

Subsequent code-level verification (`WP-FE-SEC-01`) in [ProductHostExtensions.cs](../../../src/RetailFlow.Api/Hosting/ProductHostExtensions.cs) established that Product Host already enforces a complete, intentional same-origin CSRF defense without `IAntiforgery`:
1. Host-only `__Host-RetailFlow.Session` cookie (`HttpOnly`, `Secure`, `SameSite=Lax`, `Path=/`, server-side `SqlSessionTicketStore`).
2. Required custom non-safelisted header `X-CSRF: 1` on authenticated state-changing requests (`POST`, `PUT`, `PATCH`, `DELETE`).
3. Fetch Metadata (`Sec-Fetch-Site` restricted to `same-origin` or `none` when present) and `Origin`/`Referer` scheme/host/port validation (`IsSameOriginIfPresent`).
4. No cross-origin credentialed CORS policy.

## Proposed Decision
1. **Supersede the `IAntiforgery` expectation in `ADR-007`:** Do **not** require an `IAntiforgery` synchronizer-token endpoint or bootstrap endpoint for the accepted Same-Origin React SPA MVP.
2. **Preserve the implemented backend contract:** Retain `__Host-RetailFlow.Session`, `X-CSRF: 1`, `Sec-Fetch-Site`, `Origin`/`Referer` validation, and `credentials: 'same-origin'` in the React API client (`ADR-FE-003`).
3. **Conditional re-evaluation trigger:** Introduce `IAntiforgery` synchronizer tokens **only** if a future owner-approved architecture change moves the SPA to a separate origin, enables credentialed CORS, or identifies a threat-model weakness requiring per-request cryptographic tokens.

## Consequences & Risks
- Eliminates unnecessary backend endpoint churn and token-synchronization failure modes in the Same-Origin SPA.
- Preserves `ADR-007`'s accepted Same-Origin hosting and COD decisions untouched.
- Requires browser E2E verification of `X-CSRF: 1`, Fetch Metadata, `Origin`/`Referer`, and `401`/`403` handling when the React foundation is built (`WP-FE-01B`).
