---
trigger: glob
globs: "**/*.tsx, **/*.ts, **/*.jsx, **/*.js, **/*.css, **/*.scss"
description: Apply when changing React, TypeScript, browser authentication, client routing, state, accessibility, or frontend tests.
---
# Frontend
- Inspect actual client app presence, package manager, lockfile, framework, and existing patterns before assuming a frontend exists.
- Treat API contracts as the boundary; do not duplicate business authorization or tenant security in the browser.
- Avoid storing bearer credentials/session secrets in localStorage/sessionStorage unless an accepted security decision explicitly requires and justifies it.
- Handle loading, empty, validation, error, unauthorized, forbidden, and retry states.
- Use accessible semantics, keyboard behavior, responsive layouts, and focused component tests.
- Do not create a frontend project or install dependencies unless the task explicitly authorizes it.
- Avoid synchronous `setState` inside `useEffect` (`react-hooks/set-state-in-effect`): derive loading state using the repository's `reloadTick`/`settledKey` + `AbortController` + `cancelled` guard pattern, and do not include locale flags (e.g., `isAr`) in fetch effect dependencies.
- In Playwright E2E tests, never use `.first()` or `.nth()` to hide strict-mode ambiguity: prefer stable IDs (`#loginEmail`, `#loginPassword`, `#verify-totp-0`), form-scoped submits, and `data-testid` row locators (e.g., `owner-row-{email.toLowerCase()}`, `invitation-row-{id}`).
- Live E2E specs (`*-live.spec.ts`) must not use `page.route()` mocks; assert DTO allowlists plus recursive sensitive-key exclusion, and release TOTP lock files before sleeping.
