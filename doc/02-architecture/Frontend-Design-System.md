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

- **Primitives (`ui/`):** Owned theme-agnostic wrappers built on unified `radix-ui` (`^1.8.2`) with `data-slot`, `cn()`, and `z-[var(--z-overlay)]`/`z-[var(--z-toast)]` tokens: `Button`, `Input`, `NumericInput`, `PasswordInput`, `Textarea`, `Label`, `FormField`, `Select` (with CSP `nonce`), `Badge`, `Card`, `Table`, `Alert`, `Dialog`, `DropdownMenu` (theme-isolated, no `rf-merchant-portal` leak), `Toast`, `Tooltip` (used by `MerchantSidebar`), `Tabs`, `Checkbox` (with `indeterminate`), `RadioGroup`, `Switch`, `Popover`, `Sheet` (`side="start" | "end" | "top" | "bottom"`), `Separator`, and `Skeleton`. Shared cross-app composites live in `web/src/components/shared/` (`EmptyState`, `CommandPalette`, `ApiErrorBanner`, `ProductImage`, `SortableTableHead`, `DataTableBulkActions`). Overlay enter/exit keyframes (`rf-overlay-fade-in/out`, `rf-overlay-scale-in/out`, `rf-sheet-in/out-*`) live in `web/src/styles/base/portal-and-motion.css` and are verified with Radix Presence (`data-state="closed"` → `animationend` → unmount).
- **Data Tables & Feature-Owned Filtering:** Server-first custom pagination (`1`-based, `pageSize=20`) is retained without `@tanstack/react-table` or `@tanstack/virtual`. `MobileFilterSheet` (backed by `Sheet side="bottom"`) uses feature-owned typed draft state with `Apply` / `Discard` / `Reset` (`closeOnReset={false}`) and synchronous external-state invalidation across all 7 consumers (Orders, Products, Inventory Movements, Customers, Finance, Reports, Returns); no global filter-state engine is used. `MerchantActiveFilterChips` enforces `>= 24×24px` remove targets, `>= 32px` mobile `Clear all`, and a dedicated `sr-only` `role="status" aria-live="polite" aria-atomic="true"` announcement region.
- **Merchant Card System (Balanced Premium) & Overview Architecture (Stages 01–06):** Selective Contrast surfaces (`#FFFDF8` default warm white, `#29251F` featured charcoal, `#F0E7D5` soft warm beige), `16px` radius, and full-width `.rf-brand-stats` centralized in `web/src/styles/features/merchant-workspace.css` and `MerchantKpiCard` (`surface` prop); see [`web/DESIGN.md`](../../web/DESIGN.md). The Merchant Overview unifies: (1) calm Page Header with inline status dots + compact mobile Period Controls (`< 768px` drawer), (2) single Grouped KPI Summary container (`xl:` 4-col, `768px` balanced `2×2`, `360px` stacked hero + side-by-side Orders/Units + compact AOV) with a calm group-level baseline note when no metric has a prior baseline, (3) `Recharts` `AreaChart` (`YAxis width={60}`, accurate `Area Chart` / `مخطط مساحي` label) beside flush hairline-divided Action Center rows and unified 3-metric Inventory strip, (4) Order Pipeline (Commercial, Fulfillment, Payment `COD` strip with `role="img"` distribution bars) beside COD Snapshot (`Selected Period` vs. `Cumulative Store Snapshot`), and (5) Recent Orders (`<Table>` on `md:+`, hairline-divided row list on `< md`) beside Top Products ranked list (`.rf-bento-segment` sorting, relative-to-`#1` `scaleX` bar). Brand cards (`MerchantBrandCard`) place enlarged unclipped logos (`5.5rem × 4.75rem`, flex-centered `object-contain`) beside stacked metadata without increasing card height.
- **Merchant Button System (`PillNav`-Inspired):** Strictly scoped pill geometry (`9999px`), warm tactile rim shadows, selective circular fill hover (`Primary`, `Outline`, `Destructive`), pill segmented controls, circular icon buttons, and `prefers-reduced-motion` support centralized in `web/src/styles/features/merchant-workspace.css` (see [`web/DESIGN.md`](../../web/DESIGN.md)).
- **Data Visualization:** `Recharts` (`ResponsiveContainer`, `AreaChart`) for interactive trend charts in Merchant Overview without horizontal scrollbars.
- **Domain Helpers:** `ProductImage` (`components/ProductImage.tsx`), `order-labels.ts` (`lib/order-labels.ts`), and `MerchantProductDto.primaryImageUrl` (batched server-side lookup scoped by `StoreId`).

## 4. Accessibility, Performance & Responsive Verification Scope

- **Layering & Motion Tokens:** Centralized `--z-*` scale in `web/src/styles/base/tokens.css`, GPU-composited `transform: scaleX(...)` progress indicators, `loading="lazy" decoding="async"` on product thumbnails, and global `prefers-reduced-motion` support (`portal-and-motion.css`).
- **Targets:** Wide Desktop (`1920×1080`), Desktop (`1440×900`, `1280×800`), Tablet (`768×1024`), and Small Mobile (`360×800`) in Arabic RTL and English LTR — verified with `0px` horizontal overflow, `>= 40×40px` mobile header touch targets, and logical-property positioning (`bottom-20 end-4 sm:bottom-5 sm:end-5`) for the storefront return pill.
- **Automated Gate:** Vitest (`79/79` files, `384/384` tests), `tsc -b`, `eslint`, and `vite build` pass; Playwright + `@axe-core/playwright` (`e2e/ui-primitives-phase02a.spec.ts`: `6/6` passed) verifies zero automated WCAG violations, keyboard navigation (`Tab` / `Enter` / `Space` / `Escape` / RTL arrows), `reducedMotion: "reduce"`, exit animation lifecycles, and absence of DEV-only harness leakage in production bundles (`PROD_BUNDLE_HARNESS_HITS=0`).
- **Manual Limitation:** Automated axe checks do not prove full WCAG 2.2 AA conformance; manual screen-reader checks remain a release-gate checklist item.

## Phase 03.4.3–03.4.3.4 Authenticated Responsive & Accessibility Verification

- **Live Isolated E2E Infrastructure:** SQL Server 2022 TLS + Redis 8 TLS/ACL + `RetailFlow.E2E.Seeder` (`9/9` self-tests) + `RetailFlow.Api` (`Production` mode, `RequireAdminMfa=true`, `RequireMerchantMfa=true`, least-privilege `retailflow_e2e_app`, `/health/ready` & `/health/live` `200`).
- **RBAC Matrix Verified Live:** Anonymous blocked (`401`); Merchant allowed on own store (`200`), denied cross-tenant (`403`) and Platform Admin (`403`); Platform Admin allowed on `/api/platform/stores` (`200`), denied on merchant store routes (`403`).
- **Responsive Route Coverage:** `100` live authenticated checks (`72` Merchant across 15 routes, `28` Platform Admin across 6 sections) with `0` horizontal overflows (`360px`–`1920px`).
- **Mobile Navigation Drawer (`#mobileSidebarTrigger`):** Verified at `360×800`, `390×844`, and `430×932` (open, focus trap/restore, Escape, backdrop click, navigate-to-Orders auto-close, `0` overflow).
- **Accessibility Fixes (P1, Verified Live):**
  - `MerchantSparkline`: added `accessibilityLayer={false}` to eliminate `aria-hidden-focus` violations on decorative KPI sparklines.
  - `MerchantAnimatedCounter` + `MerchantOverviewBento`: added `currencyClassName` prop and passed `text-[var(--merchant-card-featured-muted)]` for contrast on the dark featured KPI card (`2.25:1` → passing).
  - `MerchantOwnersSection`: added localized `<TableCaption className="sr-only">` to Owners and Invitations desktop tables (not rendered on mobile cards).
- **Live Axe-Core (`wcag2a`/`wcag2aa`):** `0` severe/minor violations across `merchant:overview`, `orders`, `products`, `finance`, `reports`, `owners`, `admin:stores`, and `admin:audit` (desktop & mobile `390×844` / `767×1024`).
- **Manual NVDA/VoiceOver:** Not executed (remains a release-gate checklist item).
- **Platform Admin `/platform/auth` Routing:** Intentional alias (`router.tsx`) rendering console in-place; persists across refresh, direct auth navigation, and browser Back/Forward.

