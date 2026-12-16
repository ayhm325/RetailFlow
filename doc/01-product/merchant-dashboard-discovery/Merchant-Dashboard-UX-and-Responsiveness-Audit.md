# RetailFlow — Merchant Dashboard UX, Responsiveness, Localization & Accessibility Audit

- **Branch:** `feature/wp-qa-01g-and-storefront-updates`
- **HEAD Commit SHA:** `0db2d468ccd3ac24b111d3db5fb38d4a1f7c07b7` *(plus uncommitted working-tree changes)*
- **Investigation Date:** `2026-12-15`
- **Verification Status:** `VERIFIED IN SOURCE CODE` (Live browser / Axe-Core / visual screenshot check: `UNABLE TO VERIFY` in read-only sandbox).

---

## 1. Responsive Layout Audit (Desktop, Tablet, Mobile)

- **Desktop (`>= 1024px`):**
  - Shell uses `.rf-merchant-shell` (`width: min(100% - 1.5rem, 102rem)`), sticky sidebar (`256px` expanded / `76px` collapsed, `top: 76px`), and `flex-1 min-w-0` main content (`MerchantDashboardPage.tsx:L267-L309`, `MerchantSidebar.css:L4-L41`).
  - Overview uses 4-col KPI grid (`xl:grid-cols-4`), 4-col directory bar (`lg:grid-cols-4`), 7:5 chart grid (`lg:grid-cols-12`), and 4:5:3 bottom row.
  - Tables render full semantic `<Table>` layouts (`Orders`: 7 cols, `Products`: 10 cols, `Categories`: 6 cols, `Zones`: 5 cols).
- **Tablet (`768px – 1023px`):**
  - Sidebar remains visible (`@media (min-width: 768px)`).
  - **Defect (`VERIFIED IN SOURCE CODE`):** On `768px–1023px`, `useCompactViewport()` (`max-width: 767px`) is `false`, so the 10-column Products table and 7-column Orders table render alongside the `256px` sidebar (unless collapsed), leaving ~`480px–720px` for 10 columns + action buttons, causing tight wrapping or horizontal scroll inside the table container.
- **Mobile (`< 768px`):**
  - Sidebar collapses to `.rf-sidebar-mobile-only` trigger button (`#mobileSidebarTrigger`, `44x44px` min) opening a Radix `Dialog` drawer (`MerchantSidebar.tsx:L277-L300`).
  - `useCompactViewport()` switches Orders, Products, Categories, and Delivery Zones from `<Table>` to stacked card lists (`MerchantOrdersSection.tsx:L724-L767`, `MerchantProductsSection.tsx:L989-L1059`).
  - Dialogs use `max-h-[88vh]` / `max-h-[90vh]` with `overflow-y-auto` (`MerchantOrderDetailDialog.tsx:L48`, `MerchantProductFormDialog.tsx:L130`, `ProductMediaDialog.tsx:L148`).

---

## 2. Arabic (RTL) & English (LTR) Localization Audit

- **Direction & Locale (`i18n.tsx:L14-L37`, `MerchantDashboardPage.tsx:L266`):**
  - Root `document.documentElement.dir` and `lang` update on `#btnLang` toggle (`ar-JO` / `en-US`), plus `<Direction.Provider dir={isAr ? 'rtl' : 'ltr'}>` wraps the Merchant shell for Radix primitives.
  - CSS uses logical properties (`padding-inline`, `margin-inline-start`, `inset-inline-start`, `text-start`, `ps-9`, `pe-3`, `rtl:rotate-180`, `rtl:-scale-x-100`).
- **Number, Date & Currency Formatting (`web/src/lib/format.ts:L1-L92`):**
  - Uses `numberingSystem: 'latn'` and authoritative `BACKEND_CURRENCY_MINOR_UNITS` (`JOD: 3`, `SAR: 2`, etc.).
  - **Defect (`VERIFIED IN SOURCE CODE`):** `MerchantOverviewSection.tsx:L405, L586, L710, L784` and `MerchantSalesAreaChart.tsx:L111` pass `(value, currencyCode, locale)` instead of `(value, locale, currencyCode)` to `formatMoneyAmount`, breaking currency minor-unit precision (e.g., JOD renders with 2–4 decimals instead of 3).
- **Untranslated / Hardcoded Strings (`VERIFIED IN SOURCE CODE`):**
  - `AppHeader.tsx:L447`: `<span className="rf-merchant-topbar__role">Merchant</span>` is hardcoded in English even in Arabic mode.
  - `MerchantProductFormDialog.tsx:L442` & `MerchantBrandsSection.tsx:L297`: Brand `Slug` label is not localized in Arabic.

---

## 3. Accessibility (a11y) Audit

- **Strengths (`VERIFIED IN SOURCE CODE`):**
  - Skip link (`Skip to main content` -> `#main-content`) in `App.tsx:L100-L102`.
  - Single `<h1>` per page (`MerchantPageHeader.tsx:L53`, `MerchantOverviewSection.tsx:L344`).
  - `MerchantStatusBadge.tsx` always pairs localized text + icon (never color alone).
  - Live regions (`role="status"`, `aria-live="polite"`, `role="alert"`) on loading skeletons, error banners, and form validation errors.
  - `prefers-reduced-motion: reduce` handled in `MerchantSidebar.css:L310-L320` and `getMotionSafeScrollBehavior()`.
- **Defects & Improvement Opportunities (`VERIFIED IN SOURCE CODE`):**
  1. **Chart Keyboard Accessibility Defect:** `MerchantSalesAreaChart.tsx:L192-L200` uses `<circle onMouseEnter / onMouseLeave>` without `tabIndex`, keyboard focus handlers, or a data table alternative; keyboard/screen-reader users cannot inspect daily data points.
  2. **Native `<select>` Styling in Dark Mode:** `MerchantOrdersSection.tsx:L535-L583` and `MerchantProductsSection.tsx:L790-L826` mix native `<select>` elements with Radix `<Select>` components, which can render light OS dropdown popups inside the dark Obsidian Crimson theme on Windows browsers.
  3. **Clickable Table Rows Without Semantic Interactive Element:** `MerchantOverviewSection.tsx:L771-L775` attaches `onClick` to `<TableRow>` (`Latest Orders`) without a `<button>` or `<a>` or keyboard handler (`onKeyDown`), making individual rows unreachable via keyboard Tab navigation.
  4. **Touch Target Height:** Inline action buttons in `MerchantOrderActions.tsx` and `MerchantProductActions.tsx` use `min-h-8` (`32px`), below the `44px` recommended touch target on mobile cards.
