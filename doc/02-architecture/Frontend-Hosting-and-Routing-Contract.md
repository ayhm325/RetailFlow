# Frontend Hosting and Routing Contract

**Status:** Proposed contract consistent with ADR-007.

Production is same-origin: the Product Host serves built static assets from `wwwroot/`; browser API calls use relative `/api/...` URLs. Local development uses a Vite proxy to the Product Host, configured only for the local host so cookies, `Origin`, and `Sec-Fetch-Site` exercise the production security shape.

`MapProductHostEndpoints` already prevents fallback from capturing `/api/*` or `/health/*`, rejects non-GET/HEAD methods and paths with extensions, and requires browser-navigation intent plus an existing `wwwroot/index.html`. Thus API and asset misses remain 404 rather than becoming `index.html`; approved implementation must retain and test those properties.

| Route class | Owner / result |
|---|---|
| `/api/**`, `/health/**`, OpenAPI | Product Host; JSON/health semantics, never SPA fallback |
| Existing static asset with extension | Static-file middleware |
| Browser GET/HEAD navigation without extension | SPA after host fallback eligibility checks |
| Unknown SPA route | SPA route-level not-found view |
| Protected SPA route | client guard for UX only; server remains authorization authority |
| API 401 | clear session/cache, safe login navigation |
| API 403 | show access/CSRF-safe failure; do not silently redirect or retry mutation |

The router choice is intentionally deferred until owner approval. Redirect destinations must be local, route-allowlisted paths; never reflect arbitrary URL parameters.

