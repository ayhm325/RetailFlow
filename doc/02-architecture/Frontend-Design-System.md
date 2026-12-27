# RetailFlow Frontend Design System

> **Single Source of Truth:** For live token values, scoped overrides, typography, spacing, and UI state patterns, always treat [`web/DESIGN.md`](../../web/DESIGN.md) as the authoritative reference. This document summarizes architectural conventions and localization baselines.

## 1. Scoped Surfaces (`web/src/styles/`)

- **Base / Crafted Commerce (`:root`):** Warm neutrals and oxblood primary for public/customer surfaces (`web/src/styles/base/tokens.css`).
- **Merchant Workbench (`.rf-app-shell--merchant`, `.rf-merchant-shell`):** **Shopify Admin Modern Light** (`#F1F1F1` canvas, `#EBEBEB` collapsible single sidebar with `#FFFFFF` active pill, `#FFFFFF` hairline cards, `#1A1A1A` obsidian primary CTAs, pastel semantic status pills, `#008060` emerald chart accents) in `web/src/styles/features/merchant-workspace.css` — **no top header bar** when authenticated as `MerchantOwner`.
- **Platform Admin Console (`:root[data-console="platform"]`):** Cool slate/indigo console (`web/src/styles/features/platform-admin-console.css`).
- **NexaCore Storefront (`.rf-app-shell--nexacore`):** White canvas with retail red accent (`web/src/styles/themes/nexacore/`).

## 2. Localization, RTL/LTR & Typography (`web/src/lib/i18n.tsx`, `web/src/lib/format.ts`)

- **Default & Persistence:** Defaults to Arabic (`lang = 'ar'`, `dir = 'rtl'`, `locale = 'ar-JO'`). Persisted in `window.localStorage` under `retailflow.lang` (`'ar' | 'en'`). No auth tokens, tenant IDs, or PII are stored.
- **Typography:**
  - **Merchant Dashboard (mandatory):** `'Readex Pro', system-ui, -apple-system, 'Segoe UI', sans-serif` via self-hosted `@fontsource/readex-pro` (`arabic` and `latin` subsets, weights `400`, `500`, `600`, `700`), loaded in `web/src/features/merchant/pages/MerchantDashboardPage.tsx` and enforced across shell, portals, dialogs, drawers, dropdowns, tooltips, toasts, tables, charts, and print slips in `web/src/styles/features/merchant-workspace.css`.
  - **Platform Admin Console:** `'IBM Plex Sans Arabic', 'Segoe UI', Tahoma, system-ui, sans-serif` (local `@fontsource/ibm-plex-sans-arabic` keeps strict CSP `font-src 'self'` intact).
- **Bidi & Numerals (`FE-REQ-11`):**
  - All prices and counts enforce Latin digits (`0–9`, `numberingSystem: 'latn'`) and `Currency.MinorUnit` parity via `format.ts`.
  - Monetary figures and counters use `tabular-nums`.
  - Technical identifiers (slugs, emails, order codes, GUIDs, SKUs, fractions like `4 / 5`) render inside `<bdi dir="ltr">` so RTL prose never reverses punctuation or segments.

## 3. Reusable UI & Charting (`web/src/components/`, `web/src/features/merchant/`)

- **Primitives (`ui/`):** `Button`, `Input`, `Textarea`, `Select`, `Badge`, `Card`, `Dialog` (Radix UI with CSP `nonce`), `EmptyState`, `Skeleton`, `ApiErrorBanner`.
- **Data Visualization:** `Recharts` (`ResponsiveContainer`, `AreaChart`) for interactive trend charts in Merchant Overview without horizontal scrollbars.
- **Domain Helpers:** `ProductImage` (`components/ProductImage.tsx`), `order-labels.ts` (`lib/order-labels.ts`), and `MerchantProductDto.primaryImageUrl` (batched server-side lookup scoped by `StoreId`).

## 4. Accessibility & Responsive Verification Scope

- **Targets:** Desktop (`1440×900`, `1366×768`), Tablet (`768×1024`), and Mobile (`390×844`) in Arabic RTL and English LTR.
- **Automated Gate:** Playwright + `@axe-core/playwright` verifies zero automated WCAG violations, keyboard navigation (`Tab` / `Enter` / `Escape` focus return), and absence of horizontal overflow.
- **Manual Limitation:** Automated axe checks do not prove full WCAG 2.2 AA conformance; manual screen-reader checks remain a release-gate checklist item.
