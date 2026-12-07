# Frontend Localization and Formatting Standards

**Status:** Approved Product Owner Policy (Numeric Display) / `Verified` for Foundation Utilities & Merchant Operations Workspace (`WP-FE-02` & `WP-FE-03`: `web/src/lib/format.ts`, `web/src/components/ui/numeric-input.tsx`, `web/src/pages/MerchantDashboardPage.tsx`, `web/src/components/merchant/*`, `web/src/pages/MerchantDashboardPage.test.tsx`, 29 live RTL/LTR Playwright DOM scans); `Partially Verified` overall pending full Customer Storefront work package
**Baseline:** `feature/wp-fe-03-merchant-operations` (from `docs/wp-fe-sec-01-session-csrf-contract @ d73892dc0f7e89b82899e97692cb0790c2d12df9`)  
**Official Sources:** [Frontend-Official-Documentation-Register.md](../11-references/Frontend-Official-Documentation-Register.md) (`REF-A-06`, `REF-B-25`, `REF-B-26`, `REF-B-27`)  
**Traceability:** [Frontend-Standards-Traceability-Matrix.md](../09-traceability/Frontend-Standards-Traceability-Matrix.md) (`FE-REQ-11`, `FE-REQ-03`, `FE-REQ-08`)

---

## 1. Product Owner Mandatory Policy — Latin Digits Only (`0–9`)

> [!IMPORTANT] Product Owner Requirement (`FE-REQ-11`)
> All user-visible numeric digits across RetailFlow **MUST** use Western/Latin digits (`0 1 2 3 4 5 6 7 8 9`, numbering system `"latn"`) exclusively, regardless of the selected interface language (`ar` RTL or `en` LTR). Arabic-Indic digits (`٠١٢٣٤٥٦٧٨٩`) and Eastern Arabic-Indic digits **MUST NOT** be rendered in the user interface. This is a mandatory product-wide presentation rule, not an optional localization preference.

### 1.1 Covered Surfaces & UI Elements
The Latin-digit requirement applies to **both** Merchant Dashboard and Customer Storefront across Desktop, Tablet, and Mobile viewports, including:
- Dashboard metrics, KPIs, sales totals, and financial summaries
- Product prices, currency amounts, and discounts
- Order numbers, references, product IDs, and SKUs (isolated via `<bdi dir="ltr">`)
- Quantities, inventory counts, percentages, and ratios
- Pagination, result counts, dates, and times
- Charts, analytics, formatted numeric input values, validation messages containing numbers, notifications, dialogs, toasts, and tooltips

### 1.2 Representative Examples

| Element | Arabic (`lang="ar" dir="rtl"`) | English (`lang="en" dir="ltr"`) |
|---|---|---|
| Integer count | `1,250` | `1,250` |
| Currency amount | `125.50 د.أ` | `JOD 125.50` |
| Percentage | `15.5%` | `15.5%` |
| Order ID (isolated) | `<bdi dir="ltr">RF-2026-1048</bdi>` | `RF-2026-1048` |
| SKU (isolated) | `<bdi dir="ltr">SKU-CLY-01</bdi>` | `SKU-CLY-01` |
| Date & Time | `06/12/2026` • `10:30` | `06/12/2026` • `10:30` |

---

## 2. Technical Formatting Policy (ECMA-402 & MDN `Intl.*`)

### 2.1 Approved Formatter Construction
Future frontend formatting utilities **MUST** use standard JavaScript Internationalization APIs (`REF-A-06`) with `numberingSystem: "latn"` explicitly configured (`REF-B-25`, `REF-B-27`):

```typescript
const numberFormatter = new Intl.NumberFormat(locale, {
  numberingSystem: "latn",
});

const dateTimeFormatter = new Intl.DateTimeFormat(locale, {
  numberingSystem: "latn",
  // Additional approved date/time options
});
```

### 2.2 Locale Scope vs. Digit Glyphs
- **Numeric digit glyphs:** Always Latin (`numberingSystem: "latn"`).
- **Locale-sensitive grouping and decimal separators:** Controlled by the selected `locale` unless an explicit product formatting convention overrides them. Setting `numberingSystem: "latn"` does **not** automatically make grouping/decimal punctuation identical across all locales (`REF-A-06`, `REF-B-25`).
- **Currency placement and symbol/code:** Governed by the approved locale and currency presentation rules.
- **No post-format string replacement:** Do **NOT** introduce an unapproved global regex/string-replacement pass after formatting to rewrite digits.

### 2.3 Programmatic Verification
Future formatting utility unit tests **MUST** assert that every number and date/time formatter resolves to `"latn"` (`REF-B-26`):

```typescript
formatter.resolvedOptions().numberingSystem === "latn";
```

---

## 3. Numeric Input Policy

- User-facing numeric input fields (`quantity`, `price`, `discount`, `stock`) **MUST** visibly display Latin digits (`0–9`).
- Input parsing boundaries for numeric fields **MAY** normalize entered Arabic-Indic (`٠–٩`) or Eastern Arabic-Indic (`۰–۹`) digits to ASCII `0–9` during numeric parsing.
- **MUST NOT** globally transform ordinary text fields, customer/merchant names, street addresses, product descriptions, or free-form content.
- **MUST NOT** store formatted display strings as canonical numeric values; keep parsing, validation, storage, and formatting responsibilities separate.

---

## 4. Data Integrity & Backend Boundaries

- This policy governs **frontend presentation only**; stored backend database values and API contracts remain unchanged.
- Preserve exact identifiers (`OrderId`, `SKU`, store slugs) and isolate them with `<bdi dir="ltr">` in RTL contexts.
- **Never** infer currency precision from the browser locale. Currency fraction digits (`MinorUnit`) **MUST** follow the authoritative backend `Currency` configuration and agreed API contract ([Frontend-API-Contract-Strategy.md](../04-api/Frontend-API-Contract-Strategy.md), `REF-A-06` §`16.5.1`).

---

## 5. Acceptance Criteria (`FE-REQ-11`)

Every future Design System, component, and E2E test involving numeric values **MUST** verify:
1. Arabic RTL displays Latin digits (`0–9`).
2. English LTR displays Latin digits (`0–9`).
3. Number formatting remains consistent after `ar` ↔ `en` language switching.
4. Currency values use backend-defined precision (`MinorUnit`).
5. Dates and times use Latin digits.
6. Charts, tables, counters, pagination, and badges use Latin digits.
7. Numeric input fields visibly display Latin digits.
8. Technical identifiers (`SKU`, `OrderId`) remain isolated via bidirectional handling (`<bdi dir="ltr">`).
9. Zero Arabic-Indic (`٠–٩`) or Eastern Arabic-Indic (`۰–۹`) digits appear unintentionally in the rendered UI.
