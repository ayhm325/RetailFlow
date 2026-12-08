# RetailFlow Frontend Design System

This document captures the implemented frontend design tokens, localization conventions, reusable UI patterns, and accessibility baselines in `web/`.

## 1. Visual Tokens (`web/src/styles/tokens.css`)

- **Core Surface & Ink Palette:**
  - `--background` (`#FFFFFF`), `--foreground` (`#241B19`), `--card` (`#FFFFFF`), `--well` (`#F4F4F5`), `--border` (`#E4E4E7`), `--input` (`#9E8A7B`)
  - Brand & Semantic: `--primary` (`#8A2432`), `--primary-foreground` (`#FFFDF9`), `--accent` (`#B2744C`), `--destructive` (`#9B2C2C`), `--ok-bg` / `--ok-ink` (`#E6F2E8` / `#2C623E`), `--warn-bg` / `--warn-ink` (`#FDF3DC` / `#8C5814`), `--ring` (`#8A2432`)
- **Merchant / Platform Navigation Tokens:**
  - `--sidebar-bg` (`#21171A`), `--sidebar-fg` (`#F7EFE6`), `--sidebar-muted` (`#CBBBAE`), `--sidebar-active-bg` (`rgba(178, 116, 76, 0.22)`), `--sidebar-active-fg` (`#F6DEC2`)
- **Geometry & Density Modes (`AppDensity`):**
  - Default (`sculpted`): `--radius-card: 16px`, `--radius-control: 11px`, `--shadow-ambient` soft elevation.
  - `[data-density="editorial"]`: `--radius-card: 2px`, `--radius-control: 2px`, `--shadow-ambient: none` for dense operational tables.
- **Motion & Focus:**
  - Global `:focus-visible` uses `outline: 3px solid var(--ring); outline-offset: 2px;`.
  - `@media (prefers-reduced-motion: reduce)` reduces animation and transition durations to `0.001ms`.

## 2. Localization, RTL/LTR & Typography (`web/src/lib/i18n.tsx`, `web/src/lib/format.ts`)

- **Default & Persistence:** Defaults to Arabic (`lang = 'ar'`, `dir = 'rtl'`, `locale = 'ar-JO'`). User selection persists in `window.localStorage` under key `retailflow.lang` (`'ar' | 'en'`). Invalid or blocked storage safely falls back to `'ar'`. No auth tokens, tenant IDs, or PII are stored.
- **Bidi & Numerals:**
  - All formatted prices and counts enforce Latin digits (`0–9`) and `Currency.MinorUnit` parity via `format.ts`.
  - Monetary figures and counters use `tabular-nums` (`font-variant-numeric: tabular-nums`) to prevent layout shift.
  - Technical identifiers (store slugs, emails, order codes, GUIDs, SKUs) render inside `<bdi dir="ltr">` so RTL prose never reverses punctuation or segments.

## 3. Reusable UI Patterns (`web/src/components/`)

- **Primitives (`ui/`):** `Button`, `Input`, `Textarea`, `Select`, `Badge`, `Card`, `Dialog` (Radix UI with per-request CSP `nonce`), `EmptyState`, `Skeleton`, `ApiErrorBanner`.
- **Domain Helpers:**
  - `ProductImage` (`components/ProductImage.tsx`): Safe image rendering with fallback placeholder when `primaryImageUrl` is absent or fails to load.
  - `order-labels.ts` (`lib/order-labels.ts`): Shared bilingual status, delivery, and recovery labels used consistently across Customer and Merchant order views.
  - `DesignSystemPreview` (`components/DesignSystemPreview.tsx`): Reference showcase for tokens and primitives.

## 4. Accessibility & Responsive Verification Scope

- **Responsive Targets:** Desktop (`1440×900`), Tablet (`768×1024`), and Mobile (`390×844`) in both Arabic RTL and English LTR.
- **Automated Gate:** Playwright + `@axe-core/playwright` verifies zero automated WCAG violations, keyboard-only navigation (`Tab` / `Enter` / `Escape` focus return), and absence of horizontal overflow on rendered views.
- **Manual Limitation:** Automated axe checks do not prove full WCAG 2.2 AA conformance; manual screen-reader verification (NVDA / VoiceOver) remains a manual release-gate checklist item.
