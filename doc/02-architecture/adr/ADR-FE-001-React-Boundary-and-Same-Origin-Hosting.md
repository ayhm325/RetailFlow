# ADR-FE-001: React Boundary and Same-Origin Hosting

**Status:** Proposed  
**Decision:** Put authored SPA source in `web/`; publish only production build assets to Product Host `wwwroot/`; use relative API URLs and a same-origin Vite proxy locally.  
**Context/evidence:** ADR-007; `ProductHostExtensions.UseDefaultFiles`, `UseStaticFiles`, and guarded `MapFallback`.  
**Alternatives:** source directly in `wwwroot/` (mixes authored/generated files); separate production origin (conflicts with ADR-007 and broadens CORS/cookie risk).  
**Consequences:** requires approved build orchestration and deep-link/static/API-miss tests; no backend change proposed.

