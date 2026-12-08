# ADR-FE-003: Browser Session and CSRF Integration

- **Status:** Proposed
- **Decision:** Preserve same-origin cookies; use controlled relative API destinations and `credentials: 'same-origin'`; attach `X-CSRF: 1` for POST/PUT/PATCH/DELETE; do not set browser-managed source headers. Handle 401 with identity/cache cleanup, and 403 as a distinct authorization or CSRF failure without automatic logout/retry.
- **Context/evidence:** `ProductHostExtensions.UseProductHostPipeline`, `RetailFlowCookieEvents`, and [Frontend-Session-and-CSRF-Integration.md](../../06-security/Frontend-Session-and-CSRF-Integration.md).
- **Alternatives rejected:** JWT/localStorage; a newly invented antiforgery-token endpoint. Synchronizer tokens remain optional only for a changed threat/deployment model.
- **Consequences:** requires browser tests for marker, Fetch Metadata, Origin/Referer, 401/403 and cache cleanup; no server behavior change.
