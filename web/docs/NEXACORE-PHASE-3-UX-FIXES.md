# NexaCore Phase 3 — UX Corrections

## User-reported issues addressed
- Rebuilt the NexaCore symbol as an angular **N** rather than the previous M-like mark.
- Reworked desktop header proportions to follow the supplied reference: brand at the left, wide search in the middle, account/favorites/cart actions at the right, with a compact second navigation row.
- Reduced NexaCore footer vertical padding and link spacing to avoid an oversized footer.
- Simplified the hero to one message, one short supporting sentence, and one primary CTA. Removed contact card, store type, currency, product count, and redundant delivery/pickup badges from the hero.
- Hero visual now uses a dedicated visual column with contain sizing, preserving the workstation image rather than cropping it.
- Tuned NexaCore product image surfaces to dark hardware-friendly backgrounds and `object-fit: contain`.

## Cart product image limitation (important)
The current frontend `CartItemDto` contract contains `productId`, `productName`, `sku`, unit price, quantity, line total, and availability — it does **not** contain `primaryImageUrl` or an image collection. `CartItemRow` therefore passes `undefined` to `ProductImage`, which intentionally displays its empty-state placeholder. This is not a CSS rendering defect and cannot be fixed reliably from the current cart response without guessing product media.

Recommended backend-compatible follow-up: add a nullable `primaryImageUrl` field to the cart item response (and optionally `images[]` for gallery thumbnails), populated from the same published product media used by the catalog. The frontend can then pass `item.primaryImageUrl` to `ProductImage` without an extra request per cart row. This is intentionally not implemented here because the requested boundary is no backend/API contract changes.

## Category imagery limitation
The existing category DTO does not expose category image URLs. The category showcase remains data-driven and uses its current visual fallback. For photo-led category tiles like the supplied reference, add an optional `imageUrl` to the public category DTO and upload category imagery through the merchant media workflow. No unrelated stock photos were assigned to categories.

## Architecture preserved
No routes, DTOs, API endpoints, database entities, authentication, cart logic, or checkout logic were changed. NexaCore styling remains tenant-scoped. Other stores and the merchant/platform interfaces retain their existing theme.

## Verification
The ZIP was created from source. `node_modules` is absent from the provided archive, so local typecheck, lint, unit tests, and production build must be run after `npm ci`.
