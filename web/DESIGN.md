# RetailFlow Web Design System (`DESIGN.md`)

Single source of truth for verified styling tokens, typography, RTL/LTR conventions, UI states, and responsive patterns in `web/`.

RetailFlow uses **Tailwind CSS v4** (`@theme inline` in `src/styles/base/tokens.css`). There is no `tailwind.config.*`. Component configuration lives in `components.json`.

---

## 1. Style Scopes

Storefront composition is vertical-neutral: the store identity, category taxonomy, product imagery, brands, pricing, and service availability come from the resolved public store/catalog data. Do not introduce electronics, fashion, grocery, or other industry assumptions into shared storefront copy or layout defaults.

The public Storefront uses a Modern Editorial Commerce visual layer: warm paper and cream surfaces, deep wine primary actions, clay accents, muted sage service cues, restrained gradients, subtle depth, and motion-safe micro-interactions. Keep the visual system vertical-neutral and let merchant identity/catalog imagery remain the dominant brand signal.

Do not mix tokens across scopes. Each surface overrides `:root` intentionally:

| Scope | Selector | Source | Character |
| --- | --- | --- | --- |
| **Base / Crafted Commerce** | `:root` | `src/styles/base/tokens.css` | Warm neutrals, oxblood primary |
| **Editorial Density** | `[data-density="editorial"]` | `src/styles/base/tokens.css` | Crisp surface, tighter radii for dense tables |
| **Merchant Workbench** | `.rf-app-shell--merchant` / `.rf-merchant-shell` | `src/styles/features/merchant-workspace.css` | **RetailFlow Warm Editorial** (soft Cream / Butter Yellow / Pale Peach gradient canvas, full-width sticky `#1F1D1A` header with brand/search/preview/lang/bell, `220px` collapsible charcoal sidebar with floating edge toggle & `#E8C98A` section labels, `#FFFFFF` / `#FFFDF9` surfaces, `#22201D` obsidian CTAs) |
| **Platform Admin Console** | `:root[data-console="platform"]` | `src/styles/features/platform-admin-console.css` | Cool slate/indigo console |
| **Universal Storefront** | `.rf-app-shell--store-customer` | `src/styles/themes/storefront/clean-universal-storefront.css` | Clean flat neutral palette (`#f6f7f9` canvas, `#ffffff` surfaces, `#111827` primary actions, `#e5e7eb` hairline borders); zero decorative effects; isolated from Merchant & Admin |

---

## 2. Color Tokens & Semantic Usage

Use semantic utility classes (`bg-primary`, `bg-card`, `bg-well`, `text-muted-foreground`, `border-border`) instead of hardcoded hex values.

### Base (`:root`)

| Role | Token | Value |
| --- | --- | --- |
| Canvas | `--background` | `#ffffff` |
| Surface | `--card`, `--popover` | `#fffdfa` |
| Recessed surface | `--well` | `#eee7dd` |
| Muted surface | `--muted` | `#eee8df` |
| Primary text | `--foreground`, `--card-foreground` | `#261d1b` |
| Muted text | `--muted-foreground` | `#6f6058` |
| Primary brand | `--primary` / `--primary-foreground` | `#842b3b` / `#fffaf6` |
| Secondary | `--secondary` / `--secondary-foreground` | `#e9dfd3` / `#332522` |
| Accent | `--accent` / `--accent-foreground` | `#a96f49` / `#fffaf6` |
| Border / Input / Ring | `--border` / `--input` / `--ring` | `#e4dacf` / `#b7a69a` / `#842b3b` |
| Success | `--ok-bg` / `--ok-ink` | `#e8f1e9` / `#315b3d` |
| Warning | `--warn-bg` / `--warn-ink` | `#fbf0db` / `#81551d` |
| Danger | `--destructive` / `--destructive-foreground` | `#a62d35` / `#fffaf6` |

`Badge` (`src/components/ui/variants.ts`) also supports `info` (`--info-bg` fallback `#e8f0f6` / `--info-ink` fallback `#234d6e`) and `neutral` (`--neu-bg` fallback `#eee8df` / `--neu-ink` fallback `#4c3834`).

### Scoped Overrides

| Token | Merchant (Warm Editorial) | Platform Admin | Multi-vertical Storefront |
| --- | --- | --- | --- |
| `--background` | `#fbf3e4` + `--merchant-canvas-gradient` (Cream / Soft Butter Yellow / Pale Peach) | `#f4f5fa` | Warm neutral surfaces derived from the base palette; scoped to public store routes |
| `--card` / `--popover` | `#ffffff` / `#fffdf9` | `#ffffff` | `#fffdfa` |
| `--well` (`--merchant-surface-secondary`) | `#f6f2ea` | `#eef0f7` | `#eee7dd` |
| `--border` / `--input` | `#e7e0d4` / `#d3c9b8` | `#e3e6f0` | `#e4dacf` |
| `--primary` / `--primary-foreground` | `#22201d` / `#fffdf9` (hover `#34302b`, active `#171513`) | `#3b3fc4` | `#842b3b` / `#fffaf6` |
| `--sidebar-bg` / `--sidebar-fg` | `#1f1d1a` / `#f7f3ec` (muted `#b8b0a4`, active `#322e29`, accent `#e8c98a`) | — | — |
| `--accent` | `#efe9de` (gold `#7f530e`, amber `#b86b35`) | `#0b7a70` | `#a96f49` |
| `--destructive` | `#a32622` | `#c42b3c` | `#a62d35` |
| `--ok-bg` / `--ok-ink` | `#e3f4ea` / `#165238` (border `#b8dfc8`) | `#e6f6ef` / `#146142` | `#e8f1e9` / `#315b3d` |
| `--warn-bg` / `--warn-ink` | `#fceecc` / `#7a4508` (border `#ecd296`) | `#fdf3e1` / `#8a5300` | `#fbf0db` / `#81551d` |
| `--err-bg` / `--err-ink` | `#fde8e5` / `#921f1c` (border `#f2c4bd`) | — | — |
| `--info-bg` / `--info-ink` | `#e3f0f8` / `#1c4e6b` (border `#bdd6e8`) | — | — |
| `--merchant-text-primary` / `-secondary` / `-muted` | `#1f1d1a` / `#474139` / `#635a4f` | — | — |
| `--chart-1`..`--chart-6` | `#22201d`, `#b86b35`, `#2c7a56`, `#b83a2d`, `#7c7062`, `#5e6e85` | — | — |

---

## 3. Typography & Hierarchy

- **Font stacks**
  - **Merchant Dashboard (mandatory official font):** `'Readex Pro', system-ui, -apple-system, 'Segoe UI', sans-serif`
    - **Source:** Self-hosted via `@fontsource/readex-pro` (`arabic` and `latin` subsets, weights `400`, `500`, `600`, `700`), imported in `src/features/merchant/pages/MerchantDashboardPage.tsx` so strict CSP `font-src 'self'` remains intact and the font loads only on merchant routes.
    - **Scope & Inheritance:** Defined as `--rf-merchant-font-family` in `src/styles/features/merchant-workspace.css` and applied to `--font-sans`, `--font-mono`, `html:has(.rf-app-shell--merchant)`, `body:has(.rf-app-shell--merchant)`, `.rf-app-shell--merchant`, `.rf-app-header--merchant`, `.rf-merchant-shell`, `.rf-merchant-portal`, all nested form/table/code/SVG/Recharts elements, print slips (`.rf-packing-slip-sheet`), and all portaled Radix surfaces (`dialog`, `select`, `popover`, `dropdown-menu`, `tooltip`, `toast`, mobile drawer).
    - **Implementation Rules:** Do not declare `font-mono` or alternate `font-family` stacks inside `src/features/merchant/`. Use `tabular-nums` for numerical alignment and `<bdi dir="ltr">` for bidirectional isolation of SKUs, order numbers, slugs, emails, and phone numbers.
  - Global base (`application-foundations.css`): `Inter, "IBM Plex Sans Arabic", "Noto Sans Arabic", "Segoe UI", Tahoma, system-ui, sans-serif`
  - Platform Admin Console: `"IBM Plex Sans Arabic", "Segoe UI", Tahoma, system-ui, sans-serif` (`@fontsource/ibm-plex-sans-arabic` weights 400–700 loaded via `use-platform-console-theme.ts`)
- **Merchant Dashboard Font-Weight Hierarchy (Arabic RTL & English LTR)**
  - Page headings (`h1`): `font-weight: 700`, `letter-spacing: -0.02em` (reset to `0` in `[dir="rtl"]`)
  - Section / card / dialog headings (`h2`–`h4`, `CardTitle`, `DialogTitle`): `font-weight: 600`, `letter-spacing: -0.02em` (reset to `0` in `[dir="rtl"]`)
  - Body text & descriptions: `font-weight: 400`, `0.9375rem` (15px) base, `line-height: 1.65`
  - Labels, navigation items, tabs & secondary buttons: `font-weight: 500`–`600`
  - Primary action buttons & active nav items: `font-weight: 600`
  - Table headers (`TableHead`): `0.8125rem` / `font-weight: 600` (`letter-spacing: 0` and `text-transform: none` in `[dir="rtl"]`)
  - Table cells & numerical data (KPIs, prices, quantities, deltas, timestamps): `font-weight: 400`–`700` with `tabular-nums` (`font-variant-numeric: tabular-nums`); KPI primary figures `700`
- **Global scale & hierarchy**
  - Body text: `0.9375rem` (15px), `line-height: 1.65`
  - Headings (`h1`–`h6`): `text-wrap: pretty`, `letter-spacing: -0.035em` (platform card titles `-0.01em`, merchant headings `-0.02em` / `0` in RTL)
  - Card title (`CardTitle`): `text-base leading-snug font-semibold`
  - Card description (`CardDescription`): `text-sm text-muted-foreground`
  - Dialog title (`DialogTitle`): `text-lg leading-none font-semibold`
  - Table header (`TableHead`): `0.72rem` / `font-weight: 750` / `uppercase` globally; merchant tables `0.8125rem` / `600` (`letter-spacing: 0` in `[dir="rtl"]`)
- **Numeric alignment**: apply `tabular-nums` (`font-variant-numeric: tabular-nums`) to prices, quantities, counters, row numbers, and timestamps.
- **Latin digits (`FE-REQ-11`)**: enforce `numberingSystem: 'latn'` via `src/lib/format.ts` (`createNumberFormatter`, `createDateTimeFormatter`, `formatMoneyAmount`) and normalize numeric inputs via `src/components/ui/numeric-input.tsx`. Monetary formatting uses the authoritative `BACKEND_CURRENCY_MINOR_UNITS` map (`JOD`/`KWD`: 3, `SAR`/`AED`/`USD`/`EUR`/`GBP`: 2, `JPY`: 0) — never infer precision from browser locale.

---

## 4. Spacing, Border Radius & Elevation

### Border Radius Tokens

| Token | Base | Editorial | Merchant | Platform Admin |
| --- | --- | --- | --- | --- |
| `--radius-card` | `20px` | `12px` | `14px` | `18px` |
| `--radius-control` | `13px` | `9px` | `10px` | `11px` |
| `--radius-pill` | `999px` | `999px` | `999px` / `9999px` | `999px` |

### Elevation

- `--shadow-ambient`: default cards and table containers
- `--shadow-raised`: interactive/hovered cards
- `--shadow-overlay`: dialogs and modals

### Card Spacing & Nesting

- Standard `Card` (`src/components/ui/card.tsx`): `py-5`, `gap-5`; `CardHeader` / `CardContent` / `CardFooter`: `px-5`; `CardHeader`: `gap-1.5`.
- Standard grid gaps: `gap-3` (filter bars, stat strips) and `gap-4` (sections and card grids).
- **Avoid nested bordered cards**: inside merchant `Card` components, `[data-slot="table-container"]` automatically strips its inner border, border-radius, and shadow (flush editorial table). Reuse this flush pattern instead of placing bordered cards inside bordered cards.

### Merchant Dashboard Button System (`PillNav`-Inspired, Strictly Scoped)

Centralized in `src/styles/features/merchant-workspace.css` and applied exclusively to `.rf-app-shell--merchant`, `.rf-merchant-shell`, `.rf-merchant-portal`, and portaled Merchant dialogs/popovers/dropdowns/toasts (never Platform Admin, public storefront, or auth pages):

- **Tokens:** `--merchant-btn-radius: 9999px`, `--merchant-btn-ease: cubic-bezier(0.22, 1, 0.36, 1)`, `--merchant-btn-duration: 240ms`, `--merchant-btn-fill-duration: 380ms`, `--merchant-btn-shadow-primary`, `--merchant-btn-shadow-pill`, `--merchant-btn-shadow-hover`.
- **Variants:**
  - **Primary (`default`):** Deep warm charcoal pill (`linear-gradient(180deg, #2e2b27 0%, #1f1d1a 100%)`), ivory text `#fffdf9`, subtle top rim highlight, and soft warm elevation.
  - **Outline (`outline`):** Elevated crisp white pill (`linear-gradient(180deg, #ffffff 0%, #faf7f2 100%)`) matching `PillNav`'s tile rim.
  - **Secondary (`secondary`):** Warm off-white soft pill (`#f6f2ea`, hairline `#e7e0d4`).
  - **Ghost (`ghost`):** Borderless pill revealing warm sand hover tint (`#efe9de`).
  - **Destructive (`destructive`):** Deep crimson pill (`linear-gradient(180deg, #b8322e 0%, #921f1c 100%)`) with ivory text.
  - **Pill / Segmented (`PillNav`, `[role="group"]`, `.rf-bento-segment`, `.rf-brand-filter`):** Rounded-full outer capsule (`3px` padding/gap) with elevated white active pill (`--merchant-btn-shadow-pill`).
  - **Icon Buttons & Header Actions:** Circular/pill `9999px` buttons harmonized with `#1f1d1a` header and warm cards.
- **Animation & Motion Rules:**
  - Expanding circular fill (`::before` rising radial circle) is applied across all Merchant Dashboard buttons, pill/segmented controls, icon actions, header pills, and sidebar logout/edge-toggle:
    - **Light buttons** (`Outline`, `Secondary`, `Ghost`, inactive segmented/tab pills, brand actions) → fill **dark (`#22201d`)** with **ivory text/icons (`#fffdf9`)**.
    - **Dark buttons** (`Primary`, top header pills, notification bell) → fill **warm ivory (`#fffdf9`)** with **dark text/icons (`#1f1d1a`)**.
    - **Destructive buttons** (`Destructive`, sidebar logout, brand delete) → fill **soft crimson (`#fde8e5` / `#fde4e0`)** with **dark crimson text/icons (`#921f1c`)**.
  - Tactile active press feedback uses `scale(0.97)` (`0.96` on header pills).
  - `@media (prefers-reduced-motion: reduce)` disables all button transitions and transforms.
- **Accessibility:** Preserves `focus-visible` outline (`2px solid var(--ring)` with `2px` offset), `disabled` opacity (`0.56`) + `not-allowed` cursor, loading spinner states, and RTL/LTR mirroring (`letter-spacing: 0` in `[dir="rtl"]`).

### Merchant Dashboard Card Design System (Balanced Premium, Strictly Scoped)

Centralized in `src/styles/features/merchant-workspace.css` and applied exclusively to the Merchant Dashboard:

- **Selective Contrast Surface Tokens:**
  - **Default (`.rf-card-default`, `[data-slot="card"]`):** warm white `#fffdf8`, border `#e5dcd0`, radius `16px` (`--merchant-card-radius`), light warm elevation `--merchant-card-shadow`.
  - **Featured (`.rf-card-featured`, `surface="featured"`):** deep warm charcoal `#29251f` with subtle radial amber glow, border `rgba(255, 250, 240, 0.13)`, ivory text `#faf6ee`, muted `#c8beae`, accent `#e8c98a`, radius `16px`. Used sparingly for the highest-priority KPI hero (e.g., Confirmed Product Sales on Overview).
  - **Soft (`.rf-card-soft`, `surface="soft"`):** warm beige `#f0e7d5`, border `#dfd3bd`, charcoal ink `#1f1d1a`, radius `16px`. Used for calm status banners, Action Center clear state, and Inventory summary panel.
  - **KPI Card Spacing:** Prefer distinct, spacious individual cards (`gap-4`, `p-5`/`px-5 py-4`, `min-h-[5.5rem]`–`min-h-[8.5rem]`, `16px` radius) rather than merged hairline-divided strips across Overview, Orders, Products, and Brands.
- **Reusable Component Support:** `MerchantKpiCard` supports `surface?: 'default' | 'featured' | 'soft'`.
- **Overview 7-Component Architecture (12-Column Responsive Grid):**
  1. **Page Header & Period Controls (Stage 01):** Calm `<h1>` title followed by a single inline store metadata line with semantic status dots (no stacked badge clutter), primary/outline/icon-only mobile refresh pill hierarchy, and a compact single-line mobile period bar (`< 768px`) with expandable drawer (`الفترة`) and `h-10 sm:h-8` custom date inputs.
  2. **Row 1 — Unified Grouped KPI Summary (Stage 02, `data-testid="grouped-kpi-summary"`):** One cohesive container (`rf-card-default overflow-hidden`, zero nested cards) uniting all 4 metrics with hairline dividers (`border-border/80`). Primary Confirmed Product Sales uses a selective charcoal lead cell (`#29251f`). Adaptive grid: Desktop `xl:` `grid-cols-[1.35fr_0.9fr_1.15fr_0.85fr]`, Tablet `sm:`/`768px` balanced `2×2`, Mobile `360px`/`390px` Sales top row + Orders & Units side-by-side + compact horizontal AOV row. When no metric has a prior comparison baseline (or comparison is off), a single calm footer note replaces 4 repeated pills; mixed states always show per-metric pills.
  3. **Row 2 — Sales Analytics (`lg:col-span-8`) + Action Center & Soft Beige Inventory (`lg:col-span-4`) (Stage 03):** Responsive Recharts `AreaChart` (`YAxis width={60}` for unclipped Arabic/English compact labels, accurate `Area Chart` / `مخطط مساحي` toggle & `aria-label`, no nested scroll) beside flush hairline-divided Action Center rows (`border-s-[3px]` severity accent, zero nested box cards) and `#f0e7d5` Inventory Snapshot uniting On Hand / Reserved / Available inside one hairline-divided 3-metric strip with accessible `role="img"` distribution meter.
  4. **Row 3 — Order Pipeline (`lg:col-span-7`) + COD Financial Summary (`lg:col-span-5`) (Stage 04):** Independent Commercial, Fulfillment, and Payment (`حالة الدفع (COD)`) distributions with `role="img"` segmented distribution bars (never `progressbar` semantics) and a unified 3-column hairline-divided Payment strip, paired with COD Snapshot explicitly separating `Selected Period` (`خلال الفترة المحددة`) from `Cumulative Store Snapshot` (`اللقطة التراكمية للمتجر`) with accessible `role="img"` ratio meter and `<bdi dir="ltr">` monetary formatting.
  4. **Row 4 — Recent Orders (`lg:col-span-7`) + Top Products (`lg:col-span-5`):** Flush interactive order table paired with ranked product rows (unclipped `object-contain` `size-11` frames, amber `#1` highlight bar) and height-matched bottom action bars.
  5. **Row 4 — Recent Orders (`lg:col-span-7`) + Top Performing Products (`lg:col-span-5`) (Stage 05):** Recent Orders renders a structured `<Table>` on `md:+` (right/end-aligned `tabular-nums` totals, 3 distinct status dimensions) and switches cleanly to a compact hairline-divided mobile row list on `< md` (`0px` page overflow, zero sideways scrolling). Top Products uses `.rf-bento-segment` pill sorting (`By Units` / `By Value`), `size-11 object-contain` thumbnails with fallback, `<bdi dir="ltr">` SKUs/revenue, and accessible GPU-composited `transform: scaleX(...)` bars explicitly labeled as relative to the `#1` ranked product (never `% of total sales`).
- **Adaptive Density & Pattern Rules:**
  - Use Selective Contrast across Overview Row 1 (`1` Featured Charcoal `#29251f` hero + `3` Warm White `#fffdf8` KPI cards in a balanced `grid-cols-1 gap-4 sm:grid-cols-2 xl:grid-cols-4`) and Row 2 (`8`-col chart + `4`-col action/soft-beige inventory stack).
  - Keep tables flush inside cards (strip inner table borders/shadows).
  - Use lists, sections, and dividers instead of nested bordered cards.
- **Accessibility & States:** Explicit `loading` skeletons (with `bg-white/15` on featured charcoal), `empty`, `error` with Retry, `hover`, and `focus-visible` states; Readex Pro typography with `tabular-nums`.

---

## 5. RTL / LTR Rules

- Default document direction is Arabic RTL (`<html lang="ar" dir="rtl">` in `index.html`).
- **Logical properties only**:
  - Tailwind: `ms-*`, `me-*`, `ps-*`, `pe-*`, `start-*`, `end-*`, `text-start`, `text-end`.
  - CSS: `padding-inline`, `margin-inline`, `border-inline-start`, `inset-inline-*`.
- **Directional icon mirroring**: add `rtl:rotate-180` to `ChevronRight`, `ArrowRight`, and `ArrowLeft` (or `transform: scaleX(-1)` in CSS), matching `StoreBreadcrumbs.tsx`, `CartEmptyState.tsx`, and `AppHeaderCategoryNav.tsx`.
- **LTR isolation**: wrap slugs, error codes, trace IDs, emails, currency codes, phone numbers, and order numbers in `<bdi dir="ltr">`; use `dir="auto"` for user-entered text of unknown direction.
- **Arabic tracking & casing**: `application-foundations.css` resets `letter-spacing: 0` and `text-transform: none` under `[dir="rtl"]` for `[data-slot="table-head"]` and `.uppercase` (`@layer utilities`); do not uppercase Arabic labels.

---

## 6. Standard UI States

- **Loading skeletons**: use `<Skeleton />` (`data-slot="skeleton"`, `animate-pulse rounded-[var(--radius-control)] bg-well`), sized to match the replaced block (e.g., `h-36 w-full`).
- **Empty states** (`CartEmptyState.tsx`, `CustomerOrdersEmptyState.tsx`): centered `Card`, `py-14`, `size-16 rounded-full border border-border bg-well text-accent` icon circle, `text-lg font-bold` heading, muted description, primary action button with `ArrowLeft rtl:rotate-180`.
- **No-results states** (`PlatformAdminStoreDirectoryCard.tsx`): `rounded-[var(--radius-control)] border border-dashed border-border p-6 text-center text-sm` with bold title and muted recovery hint.
- **Error & conflict banners**:
  - API errors (`ApiErrorBanner.tsx`): `role="alert"`, `border-destructive/40 bg-destructive/10 p-3.5`, status/code `Badge`s, field error list, `<bdi dir="ltr">` trace ID.
  - Session/tenant conflict (`SessionRecoveryBanner.tsx`): `role="alert"`, `border-warn-ink/35 bg-warn-bg p-4` for tenant mismatch; `border-destructive/35 bg-destructive/10` for sign-out failure.
  - Route errors (`RouteErrorBoundary.tsx`): centered `Card` with retry and reload actions.
- **Disabled & busy buttons**: `buttonVariants` applies `disabled:pointer-events-none disabled:opacity-50`. For async busy states, pass `disabled={loading}` and pair with `<RefreshCw className="size-4 animate-spin" />` (e.g., `StoreCommercePages.tsx`). Primitive defaults (`variants.ts` / `input.tsx`) are `min-h-10` (`2.5rem`) and `min-h-9` (`2.25rem`, `sm`); `@layer components` baseline in `application-foundations.css` sets `2.625rem` (`button`), `2.375rem` (`button[data-size="sm"]`), and `2.875rem` (`input`/`textarea`/`select-trigger`), overridable by Tailwind utility classes (e.g., `h-11`).

---

## 7. Responsive Rules

- Minimum supported viewport width: `320px` (verified across `360×800`, `768×1024`, `1280×800`, `1440×900`, and `1920×1080` with `0px` horizontal overflow).
- **Merchant top header (`< 640px`):** Brand logo scales to `max-w-[5rem]` with store name hidden (`hidden sm:inline`), search and storefront preview collapse to circular `40×40px` icon buttons, and language + notification bell enforce `min-height: 2.5rem` (`40px`) touch targets in `merchant-workspace.css`.
- **Storefront floating return pill (`App.tsx`):** Anchored with logical properties (`fixed bottom-20 end-4 sm:bottom-5 sm:end-5 z-[var(--z-floating)]`) to clear both the top storefront header icons and the mobile bottom quick-navigation bar (`min-h-11` on mobile).
- **Layering tokens (`tokens.css`):** Use centralized `--z-base` (`0`), `--z-sticky` (`20`), `--z-edge-toggle` (`25`), `--z-header` (`30`), `--z-floating` (`40`), `--z-overlay` (`50`), `--z-drawer-overlay` (`90`), `--z-drawer` (`100`), and `--z-toast` (`100`) instead of hardcoded z-index literals.
- **Performance & Motion:** Non-critical product thumbnails use `loading="lazy" decoding="async"`, brand logos use `decoding="async"`, progress/ratio bars animate via GPU-composited `transform: scaleX(...)` (`origin-left rtl:origin-right`) instead of `width`, and `@media (prefers-reduced-motion: reduce)` is enforced globally in `portal-and-motion.css`.
- **Desktop table vs. mobile card view** (`PlatformAdminStoreDirectoryCard.tsx`):
  - Desktop (`>= 768px`): `<div className="hidden overflow-x-auto md:block">` with full data table.
  - Mobile (`< 768px`): `<div className="space-y-3 md:hidden">` with stacked `rounded-[var(--radius-control)] border border-border p-3` cards showing title, status `Badge`, compact metadata line, and full-width action button.
- Mobile navigation and filter drawer toggles use `lg:hidden`.
- Respect `prefers-reduced-motion: reduce` on transitions and animations.

---

## 8. Shared UI Primitives & Overlay Motion (`src/components/ui/`)

All shared primitives are built on the installed unified `radix-ui` (`^1.8.2`) package, use `data-slot` attributes and `cn()`, and remain **theme-agnostic** (never hardcode feature classes like `rf-merchant-portal` inside `src/components/ui/`; apply scope classes at feature call sites).

- **Overlays & Menus:** `Dialog` (`dialog.tsx`), `Select` (`select.tsx`), `DropdownMenu` (`dropdown-menu.tsx`), `Toast` (`toast.tsx`), `Tooltip` (`tooltip.tsx`), `Popover` (`popover.tsx`), and `Sheet` (`sheet.tsx`, `side="start" | "end" | "top" | "bottom"` with logical RTL mirroring).
  - Layering uses centralized tokens: `z-[var(--z-overlay)]` (`50`) for dialogs/selects/dropdowns/tooltips/popovers/sheets and `z-[var(--z-toast)]` (`100`) for toast viewport.
  - Enter/exit animations live in `src/styles/base/portal-and-motion.css` (`rf-overlay-fade-in/out`, `rf-overlay-scale-in/out`, `rf-sheet-in/out-*`) using `opacity` + individual CSS `scale`/`translate` so Tailwind v4 centering, popper offsets, and swipe transforms remain intact.
  - Controlled `Toast` consumers should transition `open` to `false` (rather than removing the element synchronously inside `onOpenChange(false)`) so Radix Presence finishes `rf-overlay-fade-out` before unmounting.
  - Destructive `DropdownMenuItem` uses CSS variable fallbacks so non-Merchant scopes inherit `--destructive`.
  - Global `@media (prefers-reduced-motion: reduce)` collapses animation duration to `0.001ms !important` across all overlays, popovers, sheets, and tooltips.
- **Navigation & Form Controls:**
  - `Tabs` (`tabs.tsx`): `Tabs`, `TabsList`, `TabsTrigger`, `TabsContent` (horizontal/vertical orientation, roving keyboard focus, RTL-safe; reserve for semantic tabpanels rather than URL nav links or filter chips).
  - `Checkbox` (`checkbox.tsx`): `Checkbox`, `CheckboxIndicator` (preserves `boolean | "indeterminate"`, native form submission/reset/`required`).
  - `RadioGroup` (`radio-group.tsx`): `RadioGroup`, `RadioGroupItem`, `RadioGroupIndicator` (horizontal/vertical orientation, arrow-key roving focus, native form integration).
  - `Switch` (`switch.tsx`): `Switch`, `SwitchThumb` (direction-aware `16px` thumb travel via `rtl:data-[state=checked]:-translate-x-4`, native form integration).
- **Data Table & Filtering Composites:**
  - `SortableTableHead` (`src/components/shared/SortableTableHead.tsx`): presentation-only `aria-sort` header primitive.
  - `DataTableBulkActions` (`src/components/shared/DataTableBulkActions.tsx`): page-scoped bulk bar with `role="region"`, `aria-live="polite" aria-atomic="true"` on the selected count `<span>` only, explicit scope hint, and `busy` guard.
  - `MobileFilterSheet` (`src/features/merchant/components/shared/MobileFilterSheet.tsx`): backed by `Sheet side="bottom"` with `rf-merchant-portal` applied at the call site. **Feature-owned Draft architecture:** each feature owns its typed draft state (no global filter engine). Opening snapshots applied filters; editing modifies draft only (zero URL updates, zero API requests); `Reset` with `closeOnReset={false}` resets draft only and keeps the Sheet open; `Apply` commits once and resets `page` to `1` where applicable; `Cancel`/`Escape`/backdrop discards the draft; external applied-state changes (`popstate`, Saved Views, external reset, store switch) synchronously invalidate stale drafts.
  - `MerchantActiveFilterChips` (`src/features/merchant/components/shared/MerchantActiveFilterChips.tsx`): WCAG 2.2 SC 2.5.8 target sizing (`size-6` / `24×24px` remove button, `min-h-8 sm:min-h-6` `Clear all`), `<bdi dir="auto">` values, and a single dedicated `sr-only` `role="status" aria-live="polite" aria-atomic="true"` announcement region outside the chips container (no nested live regions).
- **DEV-Only Verification Harness:** `?preview=design-system` (`src/app/DesignSystemPreview.tsx`) mounts interactive showcases for overlays, `Tooltip`/`Tabs`, `Checkbox`/`RadioGroup`/`Switch`, `Popover`/`Sheet` (including nested `Popover`), `MobileFilterSheet`, and `MerchantActiveFilterChips`, verified absent from production JS bundles (`PROD_BUNDLE_HARNESS_HITS=0`) and covered by `e2e/ui-primitives-phase02a.spec.ts` (`8/8` Playwright + `@axe-core/playwright`).

## Storefront S2.1 — Commerce discovery and product details

- Keep collection discovery consistent across shop, category, brand, deals, and new-arrivals views: clear heading/count, category context, filters, search/sort, result state, and pagination.
- Keep product pages conversion-oriented and asset-resilient: product media remains prominent, while title, availability, price, variants, quantity, and purchase action are easy to scan. Do not assume one product vertical or one image ratio.
- Product description and specifications use the existing `components/ui/tabs.tsx` primitive. Do not recreate tab semantics or keyboard navigation in feature components. Set direction explicitly for Arabic RTL / English LTR.
- New Storefront CSS must remain scoped beneath `.rf-app-shell--storefront`. Preserve locked typography and the Warm Editorial palette; respect reduced motion.
- Design references: [Shopify theme design principles](https://shopify.dev/docs/storefronts/themes/best-practices/design), [Shopify Dawn](https://github.com/Shopify/dawn), [Radix Tabs](https://www.radix-ui.com/primitives/docs/components/tabs), and [WCAG 2.2](https://www.w3.org/TR/WCAG22/). These inform patterns only; no external theme or dependency is imported.

## Storefront S2.2 — Complete customer journey finish

The Storefront theme layer now covers the full public customer journey inside `.rf-app-shell--storefront`: header/navigation/search, home merchandising, category and brand discovery, product archive and filters, product details, saved items, product comparison, customer account, order history, order tracking, cart and checkout.

- Keep customer-facing route composition consistent: the same warm paper surfaces, wine primary actions, clay accents, sage status cues, typography scale, border rhythm, and focus treatment.
- Keep all styling selectors beneath `.rf-app-shell--storefront`; do not use global `body`, `html`, or `:root` overrides for Storefront appearance.
- Product and order progress must reflect the actual data model. Order tracking currently renders five fulfillment milestones; the visual grid must accommodate five steps without truncation.
- On small screens, preserve all key actions and information, allow comparison tables to scroll within their own container, and avoid page-level horizontal overflow.
- Avoid adding another UI library. Use the installed Radix-backed primitives, Tailwind CSS v4, and Lucide icons already published in this repository.
- Reference patterns: [Shopify theme design](https://shopify.dev/docs/storefronts/themes/best-practices/design), [Shopify theme performance](https://shopify.dev/docs/storefronts/themes/best-practices/performance), [Shopify Dawn](https://github.com/Shopify/dawn), [Radix Tabs](https://www.radix-ui.com/primitives/docs/components/tabs), and [WCAG 2.2](https://www.w3.org/TR/WCAG22/).


## Platform Admin in-page component polish

Defined at the end of `src/styles/features/platform-admin-console.css`, scoped to `:root[data-console="platform"] main` plus portaled dialogs. It changes visuals only (no markup or layout changes):

- Cards: 2px indigo→teal→violet top rail (`--platform-accent-gradient`), faint corner wash, deeper indigo shadow on hover; section titles get a small gradient marker (KPI tiles excluded).
- KPI tiles (`.rf-admin-metric`): dual-tone wash and a 2px hover lift.
- Tables: tinted header band, bolder compact header text, indigo row hover with an inline-start accent bar (RTL-aware).
- Badges: status dot for `success` / `warning` / `destructive` variants that do not already include an icon.
- Inputs, selects, textareas: branded hover border and focus halo; primary buttons inside cards and dialogs use an indigo gradient.
- Alerts get a 3px inline-start stripe; skeletons use a shimmer sweep; dialogs get an accent rail and a blurred overlay.
- Sections fade up with a short stagger on mount (`animation-fill-mode: backwards`, so no transform remains afterwards). All motion is disabled under `prefers-reduced-motion: reduce`.

### Platform Admin card building blocks

Classes in `platform-admin-console.css`, used by the Store Directory, Create Store, Audit Log, Operations Health and Admin Accounts cards:

- `.rf-admin-card-icon` (+ `--teal`, `--violet`, `--emerald`, `--slate`): a gradient icon tile in card titles. Titles that contain it skip the gradient marker.
- `.rf-admin-count-chip`: the store total next to the directory title.
- `.rf-admin-filter-bar` and `.rf-admin-search`: a tinted filter well, plus a search input with a leading icon.
- `.rf-admin-empty` and `.rf-admin-empty__icon`: an empty state with a glowing icon orb.
- `.rf-admin-form-section` and `.rf-admin-option`: section labels in the create form, and selectable option cards that wrap native checkboxes.
- `.rf-admin-health-tile[data-status]` and `.rf-admin-live-badge`: a status-colored stripe and icon, and a pulsing healthy badge.
- `.rf-admin-account-row` and `.rf-admin-avatar`: gradient initials avatar rows.
- Cards reveal on scroll via `animation-timeline: view()` where supported. Motion is disabled under `prefers-reduced-motion`.
