# RetailFlow Frontend Design System

> **Single Source of Truth:** For live token values, scoped overrides, typography, spacing, and UI state patterns, always treat [`web/DESIGN.md`](../../web/DESIGN.md) as the authoritative reference. This document summarizes architectural conventions and localization baselines.

## 1. Scoped Surfaces (`web/src/styles/`)

- **Base / Crafted Commerce (`:root`):** Warm neutrals and oxblood primary for public/customer surfaces (`web/src/styles/base/tokens.css`).
- **Merchant Workbench (`.rf-app-shell--merchant`, `.rf-merchant-shell`):** **RetailFlow Warm Editorial** (soft Cream / Soft Butter Yellow / Pale Peach ambient gradient `--merchant-canvas-gradient` over `#FBF3E4`, full-width sticky `#1F1D1A` top header with store brand, `Ctrl+K` quick search, storefront preview, language toggle, and notification bell, streamlined `220px` collapsible deep warm charcoal sidebar with floating edge collapse toggle, hidden scrollbar, warm amber `#E8C98A` section labels with hairline dividers, and sign-out footer, `#FFFFFF` / `#FFFDF9` clean hairline cards, `#22201D` deep charcoal primary CTAs, warm-harmonized semantic status pills, `#B86B35` terracotta / `#22201D` charcoal chart accents) in `web/src/styles/features/merchant-workspace.css`.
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
- **Merchant Card System (Balanced Premium):** Selective Contrast surfaces (`#FFFDF8` default warm white, `#29251F` featured charcoal, `#F0E7D5` soft warm beige), `16px` radius, and spacious separate KPI cards (`gap-4`, `p-5`/`px-5 py-4`, full-width `.rf-brand-stats`) centralized in `web/src/styles/features/merchant-workspace.css` and `MerchantKpiCard` (`surface` prop); see [`web/DESIGN.md`](../../web/DESIGN.md). Brand cards (`MerchantBrandCard`) place enlarged unclipped logos (`5.5rem × 4.75rem`, flex-centered `object-contain`) beside stacked metadata without increasing card height.
- **Merchant Button System (`PillNav`-Inspired):** Strictly scoped pill geometry (`9999px`), warm tactile rim shadows, selective circular fill hover (`Primary`, `Outline`, `Destructive`), pill segmented controls, circular icon buttons, and `prefers-reduced-motion` support centralized in `web/src/styles/features/merchant-workspace.css` (see [`web/DESIGN.md`](../../web/DESIGN.md)).
- **Data Visualization:** `Recharts` (`ResponsiveContainer`, `AreaChart`) for interactive trend charts in Merchant Overview without horizontal scrollbars.
- **Domain Helpers:** `ProductImage` (`components/ProductImage.tsx`), `order-labels.ts` (`lib/order-labels.ts`), and `MerchantProductDto.primaryImageUrl` (batched server-side lookup scoped by `StoreId`).

## 4. Accessibility, Performance & Responsive Verification Scope

- **Layering & Motion Tokens:** Centralized `--z-*` scale in `web/src/styles/base/tokens.css`, GPU-composited `transform: scaleX(...)` progress indicators, `loading="lazy" decoding="async"` on product thumbnails, and global `prefers-reduced-motion` support (`portal-and-motion.css`).
- **Targets:** Wide Desktop (`1920×1080`), Desktop (`1440×900`, `1280×800`), Tablet (`768×1024`), and Small Mobile (`360×800`) in Arabic RTL and English LTR — verified with `0px` horizontal overflow, `>= 40×40px` mobile header touch targets, and logical-property positioning (`bottom-20 end-4 sm:bottom-5 sm:end-5`) for the storefront return pill.
- **Automated Gate:** Vitest (`76/76` files, `369/369` tests), `tsc -b`, `eslint`, and `vite build` pass; Playwright + `@axe-core/playwright` verifies zero automated WCAG violations, keyboard navigation (`Tab` / `Enter` / `Escape` focus return), and absence of horizontal overflow.
- **Manual Limitation:** Automated axe checks do not prove full WCAG 2.2 AA conformance; manual screen-reader checks remain a release-gate checklist item.
