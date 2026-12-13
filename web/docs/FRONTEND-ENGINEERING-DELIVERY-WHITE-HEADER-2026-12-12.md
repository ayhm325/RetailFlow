# RetailFlow Frontend — White Canvas & Merchant Header Fix

**Delivery date:** 12 December 2026  
**Base package:** `retailflow-frontend-polished-2026-12-12.zip`  
**Scope:** Frontend presentation and regression protection only.

## 1. Findings

The merchant header used the shared `--sidebar-fg` token for its text, links, and language toggle while retaining a dark header background. On a NexaCore customer/storefront route, the application intentionally switches the shared sidebar tokens to the light customer palette (`--sidebar-fg: #202938`). A merchant owner visiting the Catalog route still receives the merchant header because the header is selected from the authenticated role. The result was dark text on a dark header: Catalog, Merchant Dashboard, language, and Sign out became difficult to see.

This was a token-coupling problem between two separate surfaces (merchant header and merchant sidebar), not a failed navigation or logout action.

## 2. Changes delivered

### Merchant header

- Replaced the merchant header's dependency on sidebar color tokens with dedicated `rf-merchant-topbar__*` styles.
- Changed the merchant header to a white surface with a light border and restrained shadow.
- Set explicit colors for links, visited links, active links, hover, focus, language toggle, and Sign out.
- Added a visible active state using both `aria-current="page"` and the `is-active` class.
- Replaced the ghost Sign out button styling with a subtle outlined button whose colors are not derived from the tenant's sidebar palette.
- Kept the store identity and Merchant role visible on desktop; the role pill is removed only at very narrow widths to preserve navigation space.
- At narrow breakpoints, the header wraps to two rows rather than hiding Catalog, Merchant, language, or Sign out.
- Preserved the existing hrefs, SPA navigation callback, logout callback, user-role check, and language state behavior.

### White application canvas

- Changed the global `--background` token to white.
- Removed the warm radial body wash and set the document body and application shell backgrounds to white.
- Added a final style layer so NexaCore's older `#f6f7f9` tenant overrides cannot reintroduce a gray page canvas.
- Kept cards, borders, muted controls, and the dark merchant sidebar as separate visual surfaces for hierarchy.

### Regression protection

- Added a React Testing Library test covering the NexaCore MerchantOwner header on both `/s/nexacore` (Catalog) and `/s/nexacore/merchant` (Merchant Dashboard).
- The test checks the active link, dedicated language-toggle class, visible Sign out action, and logout callback.

## 3. Files changed

**Added**

- `src/styles/nexacore-white-shell-polish.css`
- `docs/FRONTEND-ENGINEERING-DELIVERY-WHITE-HEADER-2026-12-12.md`

**Modified**

- `src/components/shared/AppHeader.tsx`
- `src/components/shared/AppHeader.test.tsx`
- `src/styles/tokens.css`
- `src/styles/retailflow.css`
- `src/styles/index.css`
- `FRONTEND-REFACTORING-MANIFEST.json`

No Backend, API endpoint, DTO, authentication/session, CSRF, cart, checkout, tenant/store routing, or business-rule files were changed.

## 4. Verification results

| Check | Result | Notes |
|---|---|---|
| TypeScript/TSX syntax transpilation | Passed | 124 files, zero syntax diagnostics using TypeScript 5.8.3 `transpileModule` |
| CSS parsing | Passed | 8 CSS files, zero parser errors using tinycss2 1.5.1 |
| Chromium visual smoke | Passed | Isolated fixture loading the delivered CSS at 1725, 768, 390, and 320 CSS px |
| Horizontal overflow in visual fixture | None detected | `documentElement.scrollWidth` matched each viewport width |
| Sign out and language visibility in fixture | Passed | Both remained visible at all four widths |
| White body/app-shell background in fixture | Passed | Computed body and shell backgrounds were white |
| React Regression test | Added, not executed | Vitest is not installed in this environment |
| `npm run typecheck` | Not run | Dependencies are not installed |
| `npm run lint` | Not run | ESLint dependencies are not installed |
| `npm test` | Blocked | `vitest: not found` |
| `npm run build` | Not run | Vite dependencies are not installed |
| Full application/E2E/Backend integration | Not verified | The browser smoke used the real stylesheet in an isolated HTML fixture; it did not launch the React app or connect to the Product Host/Backend |

The environment has Node `22.16.0`; the project's `.nvmrc` specifies `24.22.1` and `package.json` declares a minimum supported Node range beginning at `22.22.2`. The archive intentionally excludes `node_modules` and `dist`; the existing production build must be regenerated after installing dependencies on a supported runtime.

## 5. Contrast and accessibility basis

The explicit foreground colors used for the header were checked against white using the WCAG relative-luminance contrast formula:

| Foreground | Contrast on white |
|---|---:|
| `#202938` | 14.63:1 |
| `#344054` | 10.46:1 |
| `#a91f31` | 7.17:1 |
| `#9f2534` | 7.53:1 |
| `#596579` | 5.90:1 |

All listed colors exceed WCAG 2.2 SC 1.4.3's 4.5:1 minimum for normal text. This is a targeted contrast check for the new header palette, not a full WCAG or axe audit of the application.

References:

- W3C, WCAG 2.2 — Success Criterion 1.4.3 Contrast (Minimum): https://www.w3.org/TR/WCAG22/#contrast-minimum
- W3C WAI, Understanding SC 1.4.3: https://www.w3.org/WAI/WCAG22/Understanding/contrast-minimum.html
- MDN, `:any-link` selector: https://developer.mozilla.org/en-US/docs/Web/CSS/Reference/Selectors/%3Aany-link

## 6. Replacement instructions

1. Back up the current `web` folder.
2. Extract this archive and replace the old `web` folder with the included `web/` folder.
3. Use Node `24.22.1` as specified by `.nvmrc`.
4. From the new `web` directory, run:

```powershell
nvm use 24.22.1
npm ci
npm run typecheck
npm run lint
npm test
npm run build
```

5. Launch the storefront and merchant dashboard with the real Product Host/Backend, then verify Catalog, Merchant Dashboard, language switching, and Sign out using an authenticated MerchantOwner account.

## 7. Delivery boundary

This is a source-level frontend update prepared for replacement and local verification. The targeted CSS visual smoke passed. The full dependency-backed test suite, production build, authenticated browser flow, and Backend integration remain to be run in the project's supported development environment.
