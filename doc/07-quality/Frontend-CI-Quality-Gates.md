# Frontend CI Quality Gates

**Status:** Proposed staged gates; no workflow changes in this package.

Existing CI validates .NET builds/tests, migrations, experimental Playwright, NuGet vulnerabilities, and supply-chain controls. It has no Product Host Node build or frontend gate.

| Stage | Gate | When enforceable |
|---|---|---|
| Foundation (WP-FE-01B) | lockfile-based install (`npm ci`), generated contract current, `tsc --noEmit`, lint, unit test, production build | first committed web app |
| Integration | browser tests for deep links, API 404, login/session expiry, CSRF failure, logout, tenant switch/cache clearing | first authenticated routes |
| Accessibility | targeted automated checks plus keyboard/screen-reader/manual review | first components/pages; no conformance claim from automation |
| Supply chain | Node dependency review, vulnerability scan, SBOM/secret scan coverage | when Node manifest exists |
| Visual/performance | visual regression and bundle/Core Web Vitals measurement | after stable pages and measured baseline; do not invent budgets |

Pin Node/npm in the approved foundation package and cache using the lockfile. Generated OpenAPI/type checks must run in a clean CI checkout. Add frontend files to CodeQL/language scanning only after confirming supported analysis and repository policy. Playwright’s official guidance remains applicable for end-to-end assertions, but the existing experiment is not product coverage ([Playwright](https://playwright.dev/docs/intro)).

