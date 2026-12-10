# Frontend Layout & Interaction Fixes

Baseline reference supplied by the user: `1b8d2cfb58ab587d5a730ddc7096829d86782340`

## Scope

This pass is limited to frontend layout, navigation interaction, footer flow/height, language-switch presentation, and low-risk rendering behavior. It intentionally preserves the existing NexaCore visual identity, page structure, catalog content, API contracts, and backend implementation.

## Changes

- Made the application shell a vertical flex layout and allowed the main content region to grow. The store footer now remains in normal document flow instead of being able to cover short-page content.
- Reduced NexaCore footer vertical padding, inter-column gaps, link spacing, contact-badge padding, and bottom-row spacing. Kept all existing footer sections and links.
- Hardened the mega-menu viewport behavior: bounded its height to the visible viewport, enabled internal scrolling and touch momentum, prevented nested layout clipping, and constrained the department list on smaller screens.
- Restyled the language switch as a compact pill using NexaCore's existing red brand color, with a clear hover/focus state and no additional header row.
- Added reduced-motion handling to the footer as well as the existing header/menu behavior.

## Files changed

- `web/src/app/App.tsx`
- `web/src/styles/nexacore-whiteangel-layout.css`

## Validation

- Reviewed the supplied archive and traced the shared application shell, storefront header, mega-menu, and footer styles before editing.
- Dependency installation did not complete in the execution environment, so `npm run build`, `npm run lint`, unit tests, and Playwright visual checks could not be run. This package must therefore be treated as a source-level fix awaiting a local build and browser pass, not as a verified production build.
- The supplied archive does not include Git metadata, so the supplied commit hash could not be checked against repository history or used to generate a Git diff.

## Suggested browser verification

Check the storefront at desktop, tablet, and mobile widths; open/close the category menu using mouse, keyboard, and touch; scroll long category lists; switch Arabic/English; and visit both short and long pages (cart, product details, policy pages, and orders) to confirm the footer begins after page content and never overlays it.
