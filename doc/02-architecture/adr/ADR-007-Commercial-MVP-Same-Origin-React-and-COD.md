# ADR-007: Commercial MVP Scope, Same-Origin React Hosting, and COD Extensibility

**Status:** Accepted (2026-11-26)  
**Date:** 2026-11-26  
**Owner / Approver:** Project Owner

> **Source reconciliation (2026-12-09):** This ADR records the decision and repository state as of 2026-11-26. The original statement that React source did not yet exist is historical: `web/` now contains React/TypeScript source. Same-Origin remains the accepted hosting direction, but publishing the built assets into the Product Host `wwwroot/` and verifying browser behavior still require evidence. See `doc/06-security/Security-Implementation-Update-2026-12-09.md` and `doc/10-open-items/Production-Gaps-and-Decision-Backlog.md`.

## Context
RetailFlow is currently an ASP.NET Core `net10.0` Minimal API Product Host with no React/TypeScript client source in the repository yet, and uses Cash on Delivery (`COD`) as its payment path. Clear product and hosting boundaries are required so future implementation and documentation stay aligned.

## Decision
1. **Commercial MVP Scope:** Build a production-safe commercial MVP, not a demo and not a full feature-complete enterprise suite. Distinguish **Required for MVP**, **Required for Production Safety**, **Post-MVP**, and **Future Architecture Extension**.
2. **Same-Origin React Hosting (Target Architecture):** The future React SPA will be hosted inside the ASP.NET Core Product Host using Same-Origin architecture (`Browser -> ASP.NET Core Product Host -> React SPA + API + Auth/AuthZ + Application + Domain + Infrastructure -> SQL Server`). React is **Target Architecture** until `.tsx`/`.ts` source files exist in the repository.
3. **COD for MVP with Extensible Payment Concepts:** `COD` is the approved payment method for MVP; do not implement an online payment gateway in this phase, while keeping `PaymentMethod` / `PaymentStatus` (`Pending`, `Collected`, `Voided`) separated from `OrderStatus` and `FulfillmentStatus` so future payment providers can be added without breaking the core order lifecycle.

## Consequences & Risks
- Same-Origin hosting avoids wide cross-origin CORS (`AllowAnyOrigin`/`AllowCredentials`) and leverages `__Host-RetailFlow.Session` `SameSite=Lax` cookies plus `IAntiforgery` synchronizer tokens when the React SPA is added.
- Keeping payment axes separated in `Order` prevents over-engineering in MVP while preserving future gateway extensibility.

## Evidence & References
- `CODE:` `src/RetailFlow.Api/Program.cs` (SPA fallback), `src/RetailFlow.Domain/Orders/Order.cs` (`OrderStatus`, `FulfillmentStatus`, `PaymentStatus`), `src/RetailFlow.Infrastructure/Orders/OrderService.cs` (`CollectCodPaymentAsync`).
- Related: [ADR-001](./ADR-001-Layered-Product-Host.md), [ADR-004](./ADR-004-Cookie-Authentication-and-Server-Side-Tickets.md), `doc/10-open-items/Production-Gaps-and-Decision-Backlog.md` (`GAP-012`, `GAP-016`).

> [!NOTE] Traceable Amendment Proposal (`WP-FE-SEC-01` / `WP-FE-01A-R1`, 2026-12-05)
> The historical expectation above to add `IAntiforgery` synchronizer tokens when the React SPA is built is proposed to be superseded by [ADR-015](./ADR-015-Same-Origin-SPA-Custom-Header-CSRF-Amendment.md) (`Proposed`, formerly `ADR-010`) and [Frontend-Session-and-CSRF-Integration.md](../../06-security/Frontend-Session-and-CSRF-Integration.md). The implemented `X-CSRF: 1` + Fetch Metadata + `Origin`/`Referer` + `__Host-RetailFlow.Session` (`SameSite=Lax`) contract is sufficient for the accepted Same-Origin SPA architecture without backend changes, pending owner approval of `ADR-015`.
