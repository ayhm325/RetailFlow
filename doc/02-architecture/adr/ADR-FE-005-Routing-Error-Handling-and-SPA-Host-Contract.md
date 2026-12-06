# ADR-FE-005: Routing, Error Handling and SPA Host Contract

- **Status:** Proposed
- **Decision:** the SPA owns eligible browser navigation; Product Host retains API, health, OpenAPI and asset semantics; errors map from ProblemDetails without fallback contamination.
- **Context/evidence:** `MapProductHostEndpoints.MapFallback` guards API/health, method, extension, navigation and `index.html` existence.
- **Alternatives:** catch-all fallback or client-only authorization.
- **Consequences:** requires deep-link, unknown-route, API-404 and asset-404 tests; router package remains unselected.
