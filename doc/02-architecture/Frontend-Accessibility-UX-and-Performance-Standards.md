# Frontend Accessibility, UX, Localization, and Performance Standards

**Work Packages:** `WP-FE-DOC-01` (Workstreams F & G)
**Status:** `PROPOSED` — Design & engineering standards package; no frontend UI or measurements exist yet.
**Verified Baseline:** `main @ 2c014d80092560b6f7960c52a1e8961866b55e24` (`docs/wp-fe-sec-01-session-csrf-contract`)
**Official Sources:** [Frontend-Official-Documentation-Register.md](../11-references/Frontend-Official-Documentation-Register.md)
**Traceability:** [Frontend-Standards-Traceability-Matrix.md](../09-traceability/Frontend-Standards-Traceability-Matrix.md) (`FE-REQ-08`, `FE-REQ-09`)
**Related ADRs:** [ADR-FE-001](./adr/ADR-FE-001-React-Boundary-and-Same-Origin-Hosting.md), [ADR-FE-005](./adr/ADR-FE-005-Routing-Error-Handling-and-SPA-Host-Contract.md), [ADR-FE-006](./adr/ADR-FE-006-Frontend-CI-and-Quality-Gates.md), [ADR-007](./adr/ADR-007-Commercial-MVP-Same-Origin-React-and-COD.md)

> [!NOTE] Normative Keywords & Evidence Discipline
> - `MUST` / `MUST NOT`: Mandatory when implementing the target standard or normative requirement.
> - `SHOULD` / `SHOULD NOT`: Strong engineering recommendation from Category B official documentation unless a documented trade-off justifies otherwise.
> - `PROPOSED`: Pending owner approval (`ADR-FE-001`..`ADR-FE-006`) or pending first frontend implementation (`WP-FE-01B`+).
> - `DEFERRED`: Intentionally postponed until product screens, design system, or measured baselines exist.
> - Category C UX research and design-system patterns are **explicitly advisory** and never substitute for normative accessibility or security compliance.

---

## Workstream F — WCAG 2.2 AA, WAI-ARIA APG, RTL/LTR Localization, and UX

### F.1 WCAG 2.2 Level AA Normative Matrix

#### Official Requirement
W3C Web Content Accessibility Guidelines (WCAG) 2.2 (`REF-A-02`) defines testable success criteria at Level A and Level AA. RetailFlow's future storefront and merchant admin SPA targets WCAG 2.2 Level AA conformance (`FE-REQ-08`).

#### RetailFlow Evidence
- No React application, CSS, design tokens, or UI components exist in `src/` (`WP-00`).
- Existing Playwright usage in `experiments/` is experimental and does not constitute Product Host accessibility coverage.

#### Engineering Interpretation
Accessibility conformance cannot be retrofitted cheaply after checkout, catalog, and merchant table flows are built. Every UI primitive, form control, error summary, and focus transition `MUST` be designed against exact WCAG 2.2 criteria from `WP-FE-03` onward.

| Criterion | Normative Level | Official Requirement Summary | RetailFlow Engineering Application |
|---|---|---|---|
| `1.4.3 Contrast (Minimum)` | **AA** | Normal text `>= 4.5:1`; large text (`>= 18pt` or `>= 14pt` bold) `>= 3:1` | `MUST` verify all Tailwind `@theme` foreground/background token pairs (including storefront themeable tokens and disabled/placeholder states where applicable). |
| `1.4.11 Non-text Contrast` | **AA** | UI components (inputs, buttons, focus rings, checkboxes) and graphical objects `>= 3:1` against adjacent colors | `MUST` ensure input borders, toggle states, chart bars, and custom focus indicators meet `3:1` contrast. |
| `2.1.1 Keyboard` | **A** | All functionality operable via keyboard without requiring specific timings | `MUST` support full keyboard operation (`Tab`, `Shift+Tab`, `Enter`, `Space`, `Escape`, arrow keys per APG) across storefront checkout, cart drawer, and merchant tables. |
| `2.4.3 Focus Order` | **A** | Focusable components receive focus in an order that preserves meaning and operability | `MUST` align DOM order with visual order in both `ltr` and `rtl`; modals/drawers `MUST` trap or scope focus and restore focus to the trigger on close. |
| `2.4.7 Focus Visible` | **AA** | Any keyboard-operable UI has a mode of operation where the keyboard focus indicator is visible | `MUST NOT` use `outline: none` without a high-contrast replacement (`:focus-visible` ring). |
| `2.4.11 Focus Not Obscured (Minimum)` | **AA** | When a UI component receives keyboard focus, the component is not entirely hidden by author-created content | `MUST` ensure sticky headers, cookie/announcement bars, or floating cart summaries do not completely cover focused elements (`scroll-margin-top` / `scroll-padding-top`). |
| `2.5.8 Target Size (Minimum)` | **AA** | Target size for pointer inputs is at least `24x24` CSS pixels, **except** when any of the 5 normative exceptions applies: **Spacing**, **Equivalent**, **Inline**, **User Agent Control**, or **Essential** (`REF-A-02`, `REF-B-24`) | **Project Rule (Stricter than WCAG):** RetailFlow `PROPOSED` design tokens target `>= 24x24` CSS px across all interactive component-library controls (`SHOULD` target `44x44` CSS px on primary touch actions), while documenting any intentional normative exception (e.g., **Inline** links inside prose or **User Agent Control** native inputs). |
| `3.3.1 Error Identification` | **A** | If an input error is automatically detected, the item in error is identified and described to the user in text | `MUST` pair field-level error text (`aria-describedby` + `aria-invalid="true"`) with clear ProblemDetails/validation mapping; never rely on color alone. |
| `3.3.3 Error Suggestion` | **AA** | If an input error is automatically detected and suggestions for correction are known, provide them unless security/purpose forbids | `MUST` provide actionable correction hints (e.g., expected phone/email format, min/max quantity) without leaking sensitive account existence on auth forms. |
| `3.3.7 Redundant Entry` | **A** | Information previously entered by or provided to the user in the same process `MUST` be auto-populated or available for selection | `MUST` pre-fill or allow selection of previously entered shipping/contact details across multi-step checkout unless re-entry is required for security. |
| `3.3.8 Accessible Authentication (Minimum)` | **AA** | Applies to authentication of existing users (not directly account creation): a cognitive function test is not required for **any step** in an authentication process (including MFA and recovery flows) unless at least one of the 4 normative exceptions applies: **Alternative**, **Mechanism**, **Object Recognition**, or **Personal Content** (`REF-A-02`, `REF-B-20`) | `MUST` satisfy SC 3.3.8 across password login, PlatformAdmin TOTP MFA, and recovery flows via **Mechanism** (allowing password-manager autofill/paste and OTP paste without blocking `onPaste`) or **Alternative**. **RetailFlow Project Policy:** Independently `SHOULD` preserve password-manager/paste support during registration as well (even though account creation is outside SC 3.3.8's normative scope). |
| `4.1.2 Name, Role, Value` | **A** | For all UI components, name and role can be programmatically determined; states, properties, and values can be set and notified | `MUST` use semantic HTML first (`<button>`, `<a href>`, `<input>`) and valid ARIA attributes for custom widgets, live status regions, and loading states. |

#### Proposed Decision
- `PROPOSED`: Adopt the WCAG 2.2 Level AA matrix above as the target accessibility baseline for `WP-FE-03` (`FE-REQ-08`), enforced once UI components are introduced under `ADR-FE-006`.
- `DEFERRED`: Multi-brand storefront custom theme contrast validation tooling until tenant theming capabilities are specified.

#### Verification
- Automated `axe-core` checks in Storybook and Playwright (`0` critical/serious violations) **plus** mandatory manual keyboard walkthrough, focus-not-obscured check, and screen-reader verification (NVDA / VoiceOver).

---

### F.2 WAI-ARIA Specification vs Informative APG & Radix Evaluation

#### Official Requirement
- **Normative Specifications:** W3C WCAG 2.2 (`REF-A-02`) and WAI-ARIA 1.2 (`REF-A-03`) define binding technical requirements and conformance rules.
- **Informative Guidance:** W3C WAI-ARIA Authoring Practices Guide (APG, `REF-B-19`) is **explicitly informative, not normative** — it has no formal conformance model, meaning a pattern deviation is not an automatic WCAG/ARIA failure if normative criteria (`2.1.1`, `4.1.2`) are satisfied. However, APG provides the canonical baseline for widget keyboard interactions and ARIA wiring.
- **Radix UI Primitives (`REF-B-15`):** Candidate unstyled React primitives implementing many APG patterns.

#### RetailFlow Evidence
- No component library is installed or approved yet; `Frontend-Foundation-Architecture.md` explicitly leaves accessible primitives as an owner decision after UX/design-system work.

#### Engineering Interpretation
If Radix UI (or an equivalent unstyled primitive library) is selected, **Radix primitives do NOT automatically make an application WCAG-conformant.** Radix handles structural ARIA wiring and core keyboard navigation for several widgets, but application authors remain solely responsible for:
1. Providing accessible labels (`aria-label` / `aria-labelledby`), descriptions (`aria-describedby`), and meaningful text alternatives.
2. Enforcing color contrast (`1.4.3`, `1.4.11`), focus-visible styling (`2.4.7`), focus-not-obscured (`2.4.11`), and target sizing (`2.5.8`).
3. Validating RTL arrow-key semantics, dynamic live-region announcements, form error summaries, and route-level focus management.

Required WAI-ARIA APG pattern mappings for RetailFlow:

| APG Pattern | RetailFlow Use Cases | Required Keyboard & ARIA Contract | Radix Capability Assessment |
|---|---|---|---|
| **Dialog (Modal)** | Cart drawer, quick-view, edit-product modal | `role="dialog"`, `aria-modal="true"`, `aria-labelledby`, focus trap, `Escape` closes, focus returns to trigger | Radix `Dialog` covers focus trap, `Escape`, and restoration; author `MUST` supply `Dialog.Title`, `Dialog.Description`, and `2.4.11` / `1.4.3` styling. |
| **Alert Dialog** | Destructive delete confirmation, store-switch unsaved warning, session-expiry prompt | `role="alertdialog"`, `aria-modal="true"`, initial focus on safe action or dialog container, explicit confirmation | Radix `AlertDialog` prevents accidental outside-click dismissal; author `MUST` write clear action labels. |
| **Combobox** | Storefront search autocomplete, product/category picker, country/city selector | `role="combobox"`, `aria-expanded`, `aria-controls`, `aria-activedescendant` (or roving focus), `ArrowDown`/`ArrowUp`/`Enter`/`Escape` | Not a core Radix primitive in all versions; `MUST` verify APG combobox compliance if built custom or via vetted primitive. |
| **Tabs** | Product details/reviews, merchant order tabs, settings sections | `role="tablist"`, `role="tab"`, `role="tabpanel"`, `aria-selected`, `ArrowLeft`/`ArrowRight` (reversed in RTL) | Radix `Tabs` supports `dir="rtl"` orientation; author `MUST` configure `dir` from locale context. |
| **Menu Button** | User account menu, table row action menu, store switcher | `aria-haspopup="menu"`, `aria-expanded`, `ArrowDown`/`ArrowUp`, `Home`/`End`, `Escape` | Radix `DropdownMenu` covers roving tabindex and `Escape`; author `MUST` avoid putting complex forms inside menus. |
| **Disclosure** | Filter accordions, order line-item breakdown, FAQ | `<button aria-expanded aria-controls>`, `Enter`/`Space` toggle | Native `<button>` + `Accordion`/`Collapsible`; minimal complexity, `SHOULD` prefer native/simple disclosure over heavy abstractions. |
| **Listbox** | Sort order selector, variant/size selector, status filter | `role="listbox"`, `role="option"`, `aria-selected`, keyboard selection | Radix `Select` covers APG listbox patterns; author `MUST` ensure visible focus and `24x24` px targets. |

#### Proposed Decision
- `PROPOSED`: Evaluate Radix UI Primitives (`REF-B-15`) as the candidate unstyled primitive layer for `Dialog`, `AlertDialog`, `Tabs`, `DropdownMenu`, `Select`, and `Accordion`, paired with strict author-owned checklists for labels, contrast, target sizes, and RTL directionality.

#### Verification
- Component-level keyboard interaction tests (Vitest + Testing Library / Playwright) verifying every APG key binding listed above.

---

### F.3 Storybook Accessibility Automation Boundaries

#### Official Requirement
Storybook Accessibility Testing (`REF-B-17`) integrates `axe-core` into component stories to catch structural ARIA, contrast, and label regressions early.

#### RetailFlow Evidence
- Neither Storybook nor a React component workspace exists yet.

#### Engineering Interpretation
Storybook a11y automation is an **early developer-feedback layer**, **NOT** a substitute for:
- Keyboard navigation testing across composed pages (`2.1.1`, `2.4.3`, `2.4.11`).
- Screen-reader testing (NVDA on Windows, VoiceOver on macOS/iOS) for live announcements and reading order.
- Manual focus management checks on route transitions, modals, and error summaries.
- End-to-end user task testing or any claim of WCAG 2.2 AA conformance.

Automated `axe-core` rules detect only a subset of WCAG criteria (~30–57% of issues depending on rule coverage) and cannot judge whether a focus order makes sense, whether an error message is helpful (`3.3.3`), or whether a sticky header obscures focus (`2.4.11`).

#### Proposed Decision
- `PROPOSED`: Adopt Storybook `axe-core` checks as a fast component-level gate in `WP-FE-03` (`SHOULD`), while gating release-level accessibility claims on Playwright `axe` + manual keyboard/screen-reader audit (`MUST`).

#### Verification
- Storybook test-runner execution in CI **plus** documented manual audit checklist before declaring `WP-FE-03` complete.

---

### F.4 RTL / LTR Localization Standards

#### Official Requirement
W3C WCAG 2.2 requires programmatic language identification (`3.1.1 Language of Page`, `3.1.2 Language of Parts`) and meaningful sequence (`1.3.2`), while full bidirectional UI mirroring, typography, numeric/currency formatting, and cultural localization extend beyond WCAG's scope.

#### RetailFlow Evidence
- RetailFlow targets bilingual commerce (Arabic RTL and English LTR). `PublicStoreIdentityDto.CurrencyCode` exposes the active store's ISO currency code, while [Currency.cs](../../src/RetailFlow.Domain/Currencies/Currency.cs) and [MoneyPrecision.cs](../../src/RetailFlow.Domain/Currencies/MoneyPrecision.cs) define `MinorUnit` (`0..4`, `MaxSupportedMinorUnit = 4`; e.g., `JOD` uses 3 decimal places). Note: `PublicStoreIdentityDto` currently returns `CurrencyCode` without `MinorUnit`.
- No frontend i18n framework or CSS layout exists yet.

#### Engineering Interpretation
**Note:** WCAG 2.2 does **not** cover all localization concerns (such as currency precision, calendar systems, numeral shaping, or icon semantics). RetailFlow `MUST` enforce explicit RTL/LTR engineering rules across HTML, CSS, formatting, and keyboard behavior:

1. **Document Direction & Language:**
   - `MUST` set `<html lang="..." dir="rtl" | "ltr">` dynamically based on active store/user locale.
   - `MUST` propagate `dir` into portal/primitive providers (e.g., Radix `DirectionProvider`) so portals, popovers, and tabs mirror correctly.
2. **Logical CSS Properties:**
   - `MUST` use CSS logical properties (`margin-inline-start`, `margin-inline-end`, `padding-inline`, `inset-inline-start`, `border-inline-start`, `text-align: start`) instead of physical `left`/`right` for layout and spacing.
   - Physical `left`/`right` `MUST` be restricted to genuinely directional concepts (e.g., geographic maps) and documented with a comment.
3. **Bidi Isolation:**
   - `MUST` isolate embedded LTR tokens inside RTL text (SKUs, order IDs, email addresses, URLs, phone numbers, coupon codes) using `<bdi>` or CSS `unicode-bidi: isolate` (`dir="ltr"` on phone/code inputs) so punctuation and numbers do not scramble.
4. **Typography, Numerals, Currency & Dates:**
   - `SHOULD` load appropriate Arabic + Latin font stacks with matched x-height and line-height (`line-height` in Arabic typically needs slightly more vertical breathing room than Latin).
   - `MUST` format numbers, dates, and currency via `Intl.NumberFormat` and `Intl.DateTimeFormat` with `numberingSystem: "latn"` (Latin digits `0–9` only across both `ar` and `en` per [Frontend-Localization-and-Formatting-Standards.md](./Frontend-Localization-and-Formatting-Standards.md), `FE-REQ-11`) using the store's actual `PublicStoreIdentityDto.CurrencyCode` (never hardcoding `JOD` or `$`, and never assuming 2 decimal places — e.g., `JOD` uses 3 decimal places, `JPY` uses 0, `USD`/`SAR` use 2).
   - **ECMA-402 Caveat (`REF-A-06`):** Under ECMA-402 (`13th Edition, June 2026`, §`16.5.1 CurrencyDigits`), `Intl.NumberFormat` currency-digit selection is **implementation-defined** and is not guaranteed by specification to match RetailFlow's persisted `Currency.MinorUnit` (seeded from SIX ISO 4217 List One in `CurrencyConfiguration.cs`). See [Frontend-API-Contract-Strategy.md](../04-api/Frontend-API-Contract-Strategy.md) for the unresolved `MinorUnit` metadata decision (Options A/B/C).
   - `MUST NOT` duplicate currency-precision business rules independently in the UI; backend `decimal` + `MoneyPrecision` values `MUST` remain authoritative for all financial calculations (`FE-REQ-03`).
5. **Directional Icons & Component Alignment:**
   - Directional icons (chevrons, back/forward arrows, bread-crumb separators, sidebar collapse icons) `MUST` mirror in RTL (`rtl:rotate-180` or logical icon variants).
   - Non-directional icons (checkmarks, search magnifying glass, lock, clock, trash, cart) `MUST NOT` be mirrored.
   - Checkboxes, radio labels, table column alignments, and toast positions `MUST` mirror along the inline axis.
6. **Component-Specific RTL Keyboard Behavior:**
   - `MUST NOT` apply a single blanket `ArrowLeft`/`ArrowRight` reversal rule to all widgets.
   - Keyboard navigation `MUST` follow each composite widget's actual orientation and interaction model (informed by WAI-ARIA APG `REF-B-19` as a project UX/a11y requirement): horizontal widgets (`Tabs`, horizontal `Toolbar`, horizontal `Slider`) mirror `ArrowLeft`/`ArrowRight` with `dir="rtl"`, vertical widgets (`Listbox`, vertical `Menu`) retain `ArrowUp`/`ArrowDown`, `Dialog`/`AlertDialog` focus trapping remains direction-agnostic, and **Accordion** (`https://www.w3.org/WAI/ARIA/apg/patterns/accordion/`) uses `Enter`/`Space` to expand/collapse and `Tab`/`Shift+Tab` for sequential focus navigation (APG does **not** require `ArrowUp`/`ArrowDown` between accordion headers; any optional arrow-key navigation for Accordion would be a separate project-specific choice, not a normative or mandatory APG requirement).
   - Component-level tests `MUST` verify the exact keyboard contract per widget type in both `ltr` and `rtl`.

#### Proposed Decision
- `PROPOSED`: Mandate logical CSS properties, `<html dir>`, `<bdi>` isolation, `Intl.*` formatting, and RTL-aware Radix/composite keyboard handling from the first UI work package (`WP-FE-03`).

#### Verification
- Visual regression snapshots in both `en` (`ltr`) and `ar` (`rtl`), unit tests on currency/date formatters (`JOD` 3 decimals), and manual RTL keyboard/layout walkthrough.

---

### F.5 Advisory Category C UX & Design Research

> [!IMPORTANT] Advisory-Only Boundary
> The patterns below are **Category C** expert research (`REF-C-01`, `REF-C-02`, `REF-C-03`). They are **advisory UX guidance**, NOT normative compliance standards (`Category A`) or security controls. RetailFlow `MUST NOT` copy an entire external design system (Shopify Polaris, IBM Carbon, or GOV.UK) wholesale; instead, adopt specific proven patterns tailored to RetailFlow's domain and brand.

#### Official / Expert Reference
- **Nielsen Norman Group — 10 Usability Heuristics (`REF-C-01`):** Visibility of system status, match between system and real world, user control and freedom, consistency and standards, error prevention, recognition rather than recall, flexibility and efficiency of use, aesthetic and minimalist design, help users recognize/diagnose/recover from errors, help and documentation.
- **Baymard Institute — E-Commerce Checkout & Cart Usability (`REF-C-02`):** Minimize checkout steps and form fields, clear inline validation on blur/submit, transparent shipping/COD fee breakdown before final confirmation, clear guest vs authenticated checkout paths.
- **GOV.UK / Shopify Polaris / IBM Carbon (`REF-C-03`, `REF-C-04`, `REF-C-05`):**
  - *GOV.UK Error Summary & Form Pattern:* Summary banner at top of form on submit linking directly to each invalid field, paired with inline field error text.
  - *Shopify Polaris:* Dense merchant data-table patterns (bulk selection bars, clear empty states, filter chips, resource status badges).
  - *IBM Carbon:* Structured form validation timing and keyboard-accessible data-table action patterns.

#### RetailFlow Evidence
- `ADR-007` establishes Cash on Delivery (COD) and same-origin storefront/merchant flows; no UI screens exist yet.

#### Engineering Interpretation
- **Storefront Checkout (`REF-C-02`):** Keep COD fee/delivery zone expectations visible early in cart/checkout; preserve entered address fields on validation failure (`3.3.7` + Baymard); show clear loading/idempotent submission states (`ADR-005`).
- **Forms & Errors (`REF-C-01`, `REF-C-03`):** Adopt the GOV.UK-style top error summary + inline field error pattern for multi-field forms (checkout, product creation, store settings), focusing the error summary on failed submit.
- **Merchant Admin (`REF-C-03`):** Borrow Polaris-style resource list/table clarity (clear column hierarchy, explicit empty/error states, non-destructive filter resets) without importing Polaris's visual styling or runtime dependencies.

#### Proposed Decision
- `PROPOSED`: Use `REF-C-01`, `REF-C-02`, and `REF-C-03` as UX review checklists during `WP-FE-03` screen design; keep design tokens and component implementations RetailFlow-owned.

#### Verification
- UX design review and end-to-end checkout/merchant usability walkthroughs in `WP-FE-03`.

---

## Workstream G — Performance Engineering Methodology

### G.1 Core Web Vitals & Measurement Discipline

#### Official Requirement
Google web.dev Core Web Vitals (`REF-B-16`) define user-centric performance thresholds evaluated at the **75th percentile (p75)** of real-user field page loads, segmented across mobile and desktop:
- **LCP (Largest Contentful Paint):** `<= 2.5 seconds` (loading performance)
- **INP (Interaction to Next Paint):** `<= 200 milliseconds` (interactivity / main-thread responsiveness)
- **CLS (Cumulative Layout Shift):** `<= 0.1` (visual stability)

#### RetailFlow Evidence
- **Zero frontend performance measurements exist yet (`WP-00`).** There is no committed `web/` bundle, no Lighthouse run, and no Real User Monitoring (RUM) telemetry.
- `ProductHostExtensions.cs` currently uses `UseDefaultFiles()` and `UseStaticFiles()` (`REF-B-04` evaluates `MapStaticAssets` for future pre-compression and fingerprinting).

#### Engineering Interpretation
1. **Field RUM vs. Lab Synthetic:**
   - **Lab (Synthetic)** measurements (Lighthouse, WebPageTest, Playwright traces) run in controlled environments and are ideal for CI regression detection and diagnosing bottlenecks, but they **do not** prove real-user CWV compliance (especially for `INP`, which depends on real user interactions and low-end mobile CPUs).
   - **Field (RUM)** measurements (`web-vitals` library / CrUX) capture actual p75 user experience across real devices, networks, and locales.
2. **Page-Level & Device Segmentation:**
   - Storefront product/catalog pages (LCP-critical, mobile-heavy, SEO/conversion-sensitive) have different performance profiles than merchant admin tables (INP-critical, desktop-heavy, data-dense).
   - Metrics `MUST` be segmented by page template (Storefront Home, Product Detail, Checkout, Merchant Orders/Catalog) and device class (mobile vs desktop).

#### Proposed Decision
- `PROPOSED`: Target `LCP <= 2.5s`, `INP <= 200ms`, and `CLS <= 0.1` (p75) as post-launch RUM goals (`FE-REQ-09`), and establish synthetic lab baselines only after real pages exist (`WP-FE-04`).

#### Verification
- Synthetic Lighthouse / bundle reports once pages exist, followed by field RUM (`web-vitals`) telemetry after production launch.

---

### G.2 Frontend Performance Engineering Practices

#### Official Requirement
Vite Performance Guide (`REF-B-12`), React Official Docs (`REF-B-10`), ASP.NET Core Static Files (`REF-B-04`), and web.dev CWV guidance (`REF-B-16`) define concrete levers for bundle size, rendering responsiveness, asset delivery, and visual stability.

#### RetailFlow Evidence
- No frontend code or static asset pipeline exists yet; `ADR-FE-001` proposes Vite + React 19 + TypeScript 5 + Tailwind 4 hosted from `wwwroot/`.

#### Engineering Interpretation

| Area | Engineering Standard (`MUST` / `SHOULD` / `DEFERRED`) | Rationale |
|---|---|---|
| **Bundle Splitting & Route-Level Loading** | `SHOULD` split storefront routes from merchant admin routes using `React.lazy` + route-level code splitting so storefront shoppers never download merchant dashboard/chart/table code. | Reduces initial JS parse/compile time on mobile storefront devices. |
| **React Rendering (`useMemo` / `React.memo` / Virtualization)** | `MUST NOT` scatter `useMemo`, `useCallback`, or `React.memo` everywhere by default (`REF-B-10`). Require profiler/measurement evidence (React DevTools Profiler / INP trace) before adding memoization or list virtualization (`DEFERRED` until bottleneck proven). | Premature memoization adds code complexity and dependency-array bugs without measurable gain; React 19 patterns favor clean state structure first. |
| **Image Optimization** | `MUST` set explicit `width` and `height` (or CSS `aspect-ratio`) on product/banner images; `SHOULD` use responsive `srcset`/`sizes`, modern formats (`WebP`/`AVIF`), `loading="lazy"` below the fold, and `fetchpriority="high"` on the single LCP hero/product image (never lazy-load the LCP image). | Prevents `CLS` and accelerates `LCP`. |
| **Font Loading** | `SHOULD` self-host subsetted WOFF2 fonts (Arabic + Latin) with `font-display: swap` and metric-compatible fallbacks; preload only critical above-the-fold weights. | Avoids invisible text (FOIT) and font-swap layout shifts (`CLS`). |
| **Layout Stability (`CLS`)** | `MUST` reserve space for dynamic banners, async price/stock badges, skeletons, and embedded widgets; `MUST NOT` inject content above existing viewport content without user interaction. | Keeps `CLS <= 0.1`. |
| **Long Tasks & Main-Thread Blocking (`INP`)** | `SHOULD` keep event-handler work under `50ms` (avoiding Long Tasks); break heavy synchronous work (e.g., large CSV/client exports or complex filtering) with yielding or server-side pagination/filtering. | Protects `INP <= 200ms` on mid-tier mobile devices. |
| **Query Caching & Network** | `SHOULD` configure appropriate `staleTime`, structural sharing, and automatic `AbortSignal` cancellation (`REF-B-14`, `ADR-FE-004`) to prevent redundant refetches and stale-render churn. | Reduces network waterfalls and wasted re-renders while preserving tenant isolation. |
| **Large Tables (Merchant Admin)** | `SHOULD` use **server-side pagination, sorting, and filtering** for merchant orders/products/customers; `DEFERRED` client-side virtualization unless a specific view genuinely renders hundreds of rows simultaneously. | Server-side pagination bounds DOM node count and memory naturally. |
| **Motion & `prefers-reduced-motion`** | `MUST` respect `@media (prefers-reduced-motion: reduce)` for transitions, drawers, skeletons, and carousels; `SHOULD` animate only compositor-friendly properties (`transform`, `opacity`). | Protects vestibular accessibility and avoids layout/paint thrashing. |
| **Static Asset Compression & Fingerprinting** | `MUST` emit content-hashed filenames from Vite for JS/CSS (`Cache-Control: public, max-age=31536000, immutable`) while keeping `index.html` non-immutable (`no-cache`); `SHOULD` evaluate ASP.NET Core `MapStaticAssets` vs `UseStaticFiles` (`REF-B-04`) for Brotli/Gzip pre-compression in `WP-FE-01B`. | Maximizes cache hit rate without stale-HTML/missing-chunk errors on deploy. |

#### Proposed Decision
- `PROPOSED`: Apply route-level storefront/admin splitting, explicit image dimensions, server-side table pagination, `prefers-reduced-motion`, and hashed static assets as baseline engineering practices; reject blanket `useMemo`/`React.memo`/virtualization rules.

#### Verification
- Bundle analyzer inspection on production Vite build, `Cache-Control` header verification on `wwwroot/` responses, and React DevTools / Chrome Performance trace review on interactive flows.

---

### G.3 Performance Budget Methodology

#### Official Requirement
Performance budgets (`REF-B-16`) must be grounded in measured user/lab baselines and device constraints rather than arbitrary numbers.

#### RetailFlow Evidence
- Zero frontend bundles or pages exist yet; `ADR-FE-006` explicitly warns against asserting unmeasured performance budgets.

#### Engineering Interpretation
RetailFlow `MUST NOT` invent arbitrary numeric KB or millisecond CI-failure budgets before a real application exists. Instead, follow a 3-step methodology:
1. **Phase 1 (`WP-FE-01B` Foundation):** Report initial Vite chunk sizes (`rollup-plugin-visualizer` or Vite build output) as **informational artifacts only** — no hard fail thresholds.
2. **Phase 2 (`WP-FE-04` Pre-Release):** Measure synthetic Lighthouse / WebPageTest baselines on representative Storefront and Merchant pages (throttled mobile + desktop) to establish empirical P50/P75 baselines.
3. **Phase 3 (Post-Baseline & Post-Launch):** Set regression budgets (e.g., `+10%` JS chunk growth warning, CWV lab guardrails) calibrated against the measured baseline and field RUM (`LCP <= 2.5s`, `INP <= 200ms`, `CLS <= 0.1`).

#### Proposed Decision
- `PROPOSED`: Defer enforceable numeric performance budgets to `WP-FE-04` after a real page baseline is measured (`ADR-FE-006`, `FE-REQ-09`).

#### Verification
- Recorded baseline report in `WP-FE-04` before any CI performance threshold becomes blocking.
