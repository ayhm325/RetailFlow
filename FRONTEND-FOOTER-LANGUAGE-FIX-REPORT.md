# NexaCore Footer & Language Switch Fix

## Scope

This pass is limited to the reported NexaCore storefront issue: the footer visually covering the long checkout form, the excessive footer height, and the language toggle presentation. Existing store content, page structure, routes, API contracts, and backend code are preserved.

## Changes

- Forced the NexaCore application shell and its main content region into a full-height vertical flex layout, with the footer remaining in normal document flow. The footer is explicitly prevented from using fixed/sticky positioning, viewport insets, transforms, or a constrained height.
- Disabled the shared sticky positioning on `.rf-checkout-panel-shell` for NexaCore. This prevents the tall delivery/payment form from remaining sticky while the footer enters the viewport.
- Reduced footer vertical padding, link/column spacing, intro text size, contact badge padding, and bottom-row spacing. All existing footer sections and links remain present.
- Replaced the old icon-plus-single-label language button with a visible AR/EN segmented control. The active locale is highlighted with the store's red brand color; the control remains a single accessible toggle button.
- Extended the AppHeader test to verify the selected language segment and `aria-pressed` state before and after toggling.

## Files changed

- `web/src/components/shared/AppHeader.tsx`
- `web/src/components/shared/AppHeader.test.tsx`
- `web/src/styles/nexacore-whiteangel-layout.css`

## Validation

- TypeScript/TSX syntax parsing: passed for the changed component and test file.
- CSS parsing: passed for `nexacore-whiteangel-layout.css`.
- Compared the changed tree against the previous supplied source archive: only the three files listed above differ (this report is new).
- Full `npm ci`, `npm run build`, unit tests, and Playwright/browser visual verification were not completed. `npm ci` timed out in the environment. The available Node version is `22.16.0`, below the version required by the project (`.nvmrc` specifies `24.22.1`; `package.json` requires Node `^22.22.2 || ^24.15.0 || >=26.0.0`).
- The uploaded source archive contains no `.git` directory, so commit `1b8d2cfb58ab587d5a730ddc7096829d86782340` could not be independently verified against repository history.

## Local verification recommended

Use the repository's pinned Node version, then run `npm ci`, `npm run build`, `npm test`, and the Playwright checkout flow. Specifically verify a long checkout page at desktop height, scroll through the delivery/payment fields, confirm the footer begins only after the form ends, and toggle AR/EN in both directions.
