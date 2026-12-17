# RetailFlow — Merchant Dashboard Owner Decisions & Exclusions Register

**Document type:** Canonical Product Decision & Exclusion Register  
**Date:** 16 December 2026  
**Repository:** `ayhm325/RetailFlow`  
**Branch / Local & Remote HEAD:** `feature/merchant-dashboard-completeness` @ `134f81509ea62e3eed70efbf1ae9d1324ac17703`  
**Companion canonical documents:**
- [Merchant-Dashboard-Product-Scope-and-Requirements-Baseline.md](./Merchant-Dashboard-Product-Scope-and-Requirements-Baseline.md)
- [Merchant-Dashboard-Feature-Status-Matrix.md](./Merchant-Dashboard-Feature-Status-Matrix.md)

---

## 1. Approved Decisions & Active MVP Boundaries

| Decision ID | Topic | Approved Decision | Source / Evidence | Operational Consequence |
|---|---|---|---|---|
| `DEC-001` | **MVP Inventory Boundary (`WP08-003`)** | **Approved — Option A** (16 Dec 2026). Current MVP inventory consists of: (1) Product/Variant stock visibility & adjustments in Products, (2) Overview aggregate inventory snapshot, and (3) `Inventory Movements` ledger (`GET /inventory/movements`). | Owner approval; [Feature-Code-Test-Matrix.md](../../09-traceability/Feature-Code-Test-Matrix.md#L88) | No dedicated stock-level Inventory workspace/list in current MVP. Do not repurpose `inventory-movements` or add a new `/inventory` route/endpoint without a separate future WP (`DEC-020`). |
| `DEC-002` | **Commercial & Payment Model** | **COD-first MVP** (`ADR-007`). No online card payment gateway, automated bank settlement, or online refund transfer. | `ADR-007`; [Implemented-Capabilities-and-Scope.md](../Implemented-Capabilities-and-Scope.md) | Keep `Confirmed Product Sales`, `COD Unpaid Exposure`, `COD Collected`, and future `Cash Reconciliation` / `Settlement` strictly separate. |
| `DEC-003` | **Merchant Role Model** | **MerchantOwner-only MVP**. Store management is restricted to `AppRole.MerchantOwner` with mandatory TOTP MFA. | `src/RetailFlow.Api/Merchant/MerchantEndpoints.cs` (`RequireAuthorization("MerchantOwner")`); `PlatformSecurityOptions` | Do not expose Staff, Roles, or Permissions UI until `WP-SEC-01` defines RBAC policies and identity/session contracts. |
| `DEC-004` | **Customer Identity Scope** | **Registered Store-Scoped Customers only** (read-only directory, `POST /customers/search`, profile, paged order history). | `src/RetailFlow.Api/Merchant/MerchantEndpoints.cs`; `MerchantCustomersSection.tsx` | Do not imply guest-shopper profiles, customer editing, addresses CRUD, notes, tags, or segments in current MVP UI. |
| `DEC-005` | **Delivery Zones MVP Model** | **Flat-fee named zones** (`name`, `flatFee`, `isEnabled`, `orderCount`, `version`). | `src/RetailFlow.Api/Merchant/MerchantEndpoints.cs`; `MerchantDeliveryZonesSection.tsx` | Do not imply city/district polygons, GIS maps, delivery ETA windows (`DEC-021`), or minimum/free-delivery basket rules. |
| `DEC-006` | **Product Media MVP Model** | **URL-based image references** (`ImageUrl`, `AltText`, `SortOrder`) for MVP. | `src/RetailFlow.Api/Merchant/MerchantEndpoints.cs`; `ProductMediaDialog.tsx` | Do not add binary file-upload controls until storage provider, MIME/decode validation, and tenant-scoped asset cleanup are approved (`DEC-013`, `WP-MD-13`). |
| `DEC-007` | **Search Privacy & URL State** | **PII-capable searches must stay transient** (`POST /orders/search`, `POST /customers/search`); never persist `q` in URL or `history.state`, and sanitize legacy `?q=` via `history.replaceState`. | `MerchantCustomersSection.tsx` (`134f815`); `merchant-filters.ts` & `MerchantOrdersSection.tsx` (`LOCAL ONLY`) | Any future search field that accepts phone, email, or customer name must use `POST` body transport and remain excluded from URLs and telemetry logs. |

---

## 2. Unresolved Owner Decisions (`PENDING OWNER APPROVAL`)

> **Governance rule:** No agent or developer may silently choose an option below on behalf of the owner. Implementation of any dependent feature or Work Package must stop at its **Definition of Ready** gate until the Product Owner records an explicit decision.

### `DEC-008` — Returns, Exchanges & Refund Policy
- **Status:** `PENDING OWNER APPROVAL`
- **Question:** What return window, item-condition inspection rules, exchange mechanics, and manual COD refund evidence rules govern customer-initiated returns?
- **Why it matters:** Failed-delivery inventory disposition (`RET-001`) is an operational recovery step, not a customer return/refund lifecycle (`RET-002..005`). Building returns without policy creates inventory and cash-ledger inconsistencies.
- **Available options:**
  - **Option A:** Fixed return window (e.g., 7/14 days post-delivery) with mandatory merchant receipt/inspection before restock and manual COD refund evidence.
  - **Option B:** No self-service customer returns; merchant-recorded return/refund only.
  - **Option C:** Full automated return + replacement-order exchange lifecycle.
- **Recommended option:** **Option A** (merchant-controlled return lifecycle with physical inspection before restock).
- **Impact:** Features `RET-002`, `RET-003`, `RET-004` (*Return-Specific Refund Records & Manual COD Refund Evidence*, owned by `WP-RET-01`; no online provider refund transfer per `DEC-002`), `RET-005`; Work Package `WP-RET-01` (depends on `FIN-004` collection-evidence reference only, not `FIN-005`; shared `FIN-004` ↔ `RET-004` contract **UNRESOLVED** pending design approval).

### `DEC-009` — COD Cash Reconciliation & Ledger Semantics
- **Status:** `PENDING OWNER APPROVAL`
- **Question:** Should COD cash reconciliation track per-shift/day-close cash sessions with expected vs counted cash and immutable adjustments, or only per-order collection events?
- **Why it matters:** `FIN-002`/`FIN-003` only track order-level `PaymentStatus`. Without an immutable collection ledger and reconciliation model, merchants cannot audit cash handovers or variances.
- **Available options:**
  - **Option A:** Immutable per-order collection ledger + per-shift/day-close cash session reconciliation with variance reason and immutable corrective entries.
  - **Option B:** Per-order collection event ledger only, without cash-drawer session close.
- **Recommended option:** **Option A**.
- **Impact:** Features `FIN-004` (collection ledger & evidence capability), `FIN-005` (cash session / day-close reconciliation; independent acceptance gate from `FIN-004`), `RPT-005` (`WP-MD-12 Phase 2`); Work Package `WP-FIN-01`.

### `DEC-010` — Canonical Financial & Reporting Metric Dictionary (`Net Sales`)
- **Status:** `PENDING OWNER APPROVAL`
- **Question:** How should `Net Product Sales` treat discounts, returns, shipping fees, and taxes, and on which date basis (order creation vs collection/refund date)?
- **Why it matters:** Current Overview KPIs report `Confirmed Product Sales` (`UnitPrice × Quantity` by `CreatedAtUtc`, excluding delivery fees). Relabeling or adding `Net Sales` without ratified accounting rules would misstate revenue.
- **Available options:**
  - **Option A:** Retain `Confirmed Product Sales` for MVP/P1 operational views and ratify `Net Product Sales` only after `WP-FIN-01` and `WP-RET-01` define discount/refund attribution.
  - **Option B:** Define a store-level accounting policy for discounts, shipping, tax, and returns upfront before `WP-MD-12`.
- **Recommended option:** **Option A**.
- **Implementation status note:** Option A (`Confirmed Product Sales` excluding delivery fees and excluding `Net Sales` relabeling) is preserved in `MerchantReportsService` (`WP-MD-12 Phase 1`) pending owner ratification to move `DEC-010` from `PENDING OWNER APPROVAL` to `Accepted`.
- **Impact:** Features `OVR-014`, `RPT-001`, `RPT-002`; Work Packages `WP-MD-12`, `WP-FIN-01`, `WP-MKT-01`.

### `DEC-011` — Saved Views Ownership & Persistence
- **Status:** `PENDING OWNER APPROVAL`
- **Question:** Should saved order/report filter views be persisted per user/store in SQL, shared store-wide, or kept session-only?
- **Why it matters:** Persistence requires a new store-scoped table/API and ownership rules, especially before multi-staff RBAC (`WP-SEC-01`).
- **Available options:**
  - **Option A:** Store-scoped, actor-owned saved views persisted in SQL; store-shared views deferred until `WP-SEC-01`.
  - **Option B:** Store-wide shared views managed by `MerchantOwner`.
  - **Option C:** Session-only presets without DB persistence.
- **Recommended option:** **Option A**.
- **Implementation status note:** Option A (store-scoped, actor-owned SQL Server persistence in `MerchantSavedOrderViews`, `MaxPerOwnerPerStore = 25`, `If-Match` concurrency, excluding transient `q`/`page`/`selectedOrderIds`) is implemented pending owner ratification to move `DEC-011` from `PENDING OWNER APPROVAL` to `Accepted`.
- **Impact:** Features `ORD-015`, `RPT-001`; Work Packages `WP-MD-10`, `WP-MD-12`.

### `DEC-012` — Bulk Order Mutation Policy
- **Status:** `PENDING OWNER APPROVAL`
- **Question:** Should `WP-MD-10` begin with non-mutating bulk actions (export, batch packing-slip print) only, or also support state-changing bulk order transitions?
- **Why it matters:** Bulk state transitions across orders with different `RowVersion`s, states, and stock reservations risk partial failures and concurrency conflicts.
- **Available options:**
  - **Option A:** Non-mutating bulk selection first (CSV export, batch packing-slip print); defer state-changing bulk mutations.
  - **Option B:** Support bulk confirm/advance with per-order `If-Match` validation, idempotency, and per-order outcome reporting.
- **Recommended option:** **Option A** first, then **Option B** in a follow-up phase.
- **Impact:** Features `ORD-016`, `ORD-017`, `ORD-018`; Work Package `WP-MD-10`.

### `DEC-013` — Media Upload Storage Provider & Limits
- **Status:** `PENDING OWNER APPROVAL`
- **Question:** Which object-storage provider, file-size/format limits, image-decoding validation, and orphan-cleanup lifecycle should back direct product image uploads?
- **Why it matters:** Current product media (`CAT-005`) is URL-only (`DEC-006`). Accepting binary uploads without storage isolation and MIME/decode validation introduces security and tenant-isolation risks.
- **Available options:**
  - **Option A:** Provider-neutral storage abstraction (Azure Blob / S3-compatible) with randomized store-scoped keys, MIME/magic-byte/decode validation, and cleanup on delete.
  - **Option B:** Continue URL-only media management.
- **Recommended option:** **Option A** when `WP-MD-13` is scheduled.
- **Implementation status note:** URL-only media management (`DEC-006`) remains enforced and binary image persistence remains blocked until `DEC-013` is approved; an implementation-ready provider-neutral design is documented in `WP-MD-13-Catalog-Productivity.md`, while independent catalog productivity (`CAT-011` bulk state + `CAT-012` CSV export) is implemented.
- **Impact:** Feature `CAT-010`; Work Package `WP-MD-13`.

### `DEC-014` — Persistent Notification Channels & Transport
- **Status:** `PENDING OWNER APPROVAL`
- **Question:** Which notification channels (in-app inbox only vs email/SMS/WhatsApp) and real-time transport (polling vs SignalR) should be supported?
- **Why it matters:** Durable delivery requires a transactional outbox and deduplication; external channels require provider contracts and opt-in preferences.
- **Available options:**
  - **Option A:** Durable SQL outbox + in-app notification inbox with polling fallback; optional SignalR after store-group authorization.
  - **Option B:** In-app inbox + external email/SMS/WhatsApp channels.
- **Recommended option:** **Option A**.
- **Implementation status note:** Option A (durable SQL transactional outbox `MerchantNotificationOutboxMessages`, SQL inbox `MerchantNotifications`, `MerchantNotificationOutboxProcessor` background worker, and polling-based `MerchantNotificationBell` + `MerchantNotificationsSection`; no SignalR or external email/SMS/WhatsApp) is implemented pending owner ratification to move `DEC-014` from `PENDING OWNER APPROVAL` to `Accepted`.
- **Impact:** Features `NOT-002`, `NOT-003`, `NOT-004`; Work Package `WP-MD-11`.

### `DEC-015` — Discounts & Promotional Pricing Rules
- **Status:** `PENDING OWNER APPROVAL`
- **Question:** Should promotions start as single-code fixed/percentage discounts without stacking, or support automatic rules, stacking, and free-delivery promos?
- **Why it matters:** Directly alters Cart/Checkout pricing calculation, order item snapshots, and concurrent redemption limits.
- **Available options:**
  - **Option A:** Single coupon code (fixed or percentage) per order, no stacking, server-authoritative checkout snapshot.
  - **Option B:** Automatic rules + stacking + free-delivery promos.
- **Recommended option:** **Option A**.
- **Impact:** Features `MKT-001`, `MKT-002`, `MKT-003`; Work Package `WP-MKT-01`.

### `DEC-016` — Structured Delivery Geography & Basket Thresholds
- **Status:** `PENDING OWNER APPROVAL`
- **Question:** How should delivery coverage evolve beyond named flat-fee zones (e.g., city/district codes, minimum order value, free-delivery thresholds)?
- **Why it matters:** Affects zone matching, overlap precedence, and Checkout delivery fee calculation. *(Note: Delivery ETA / time windows are tracked separately under `DEC-021`.)*
- **Available options:**
  - **Option A:** Structured administrative city/district codes + deterministic overlap priority + minimum-order/free-delivery threshold.
  - **Option B:** Polygon/GIS map zones.
- **Recommended option:** **Option A**.
- **Impact:** Features `FUL-005`, `FUL-006`, `FUL-008`; Work Package `WP-DEL-01`.

### `DEC-017` — Merchant Staff RBAC & Multi-Store Context
- **Status:** `PENDING OWNER APPROVAL`
- **Question:** What predefined staff roles/permissions should exist, and should one user be able to switch between multiple stores (`SHL-010`)?
- **Why it matters:** Requires `AppRole`/claim/session changes, MFA enforcement for staff, and cross-store isolation guarantees.
- **Available options:**
  - **Option A:** Store-scoped staff invitations + predefined least-privilege roles (`OrderManager`, `CatalogManager`, `InventoryManager`, `Viewer`) with mandatory MFA; single-store context per session.
  - **Option B:** Custom per-permission builder + multi-store switcher.
- **Recommended option:** **Option A**.
- **Impact:** Features `SEC-006`, `SEC-007`, `SEC-008`, `SHL-010`; Work Package `WP-SEC-01`.

### `DEC-018` — Tax / VAT & Statutory Invoicing
- **Status:** `PENDING OWNER APPROVAL`
- **Question:** Does RetailFlow require jurisdiction-specific tax/VAT calculation and statutory e-invoicing, or tax-inclusive pricing?
- **Why it matters:** Affects product pricing, Checkout totals, order snapshots, and legal data retention.
- **Available options:**
  - **Option A:** Tax-inclusive pricing without a separate VAT invoice engine.
  - **Option B:** Jurisdiction-specific tax engine and statutory invoice numbering.
- **Recommended option:** **Option A** until legal/tax requirements are specified.
- **Impact:** Feature `FIN-007`; Checkout, Orders, and future `WP-MD-12` reports.

### `DEC-019` — Guest Shopper Identity & Marketing Consent
- **Status:** `PENDING OWNER APPROVAL`
- **Question:** Should RetailFlow support guest shopper profiles/marketing consent, or remain strictly registered-customer-only (`DEC-004`)?
- **Why it matters:** Prevents unsafe heuristic merging of guest and registered identities and defines lawful consent/PII handling.
- **Available options:**
  - **Option A:** Keep customer workspace strictly registered-account-only.
  - **Option B:** Support guest checkout/profiles with explicit non-merging identity and consent records.
- **Recommended option:** **Option A** for the current wave.
- **Impact:** Feature `CUS-008`; Work Package `WP-CUS-01`.

### `DEC-020` — Future Stock-Level Inventory Workspace (Post-MVP)
- **Status:** `PENDING OWNER APPROVAL`
- **Question:** After MVP (`DEC-001` Option A), should a future Work Package introduce a dedicated variant-flattened, server-paged stock-level Inventory workspace separate from `WP-INV-01` (Stock Counting & Reconciliation)?
- **Why it matters:** `GET /products` is product-paged; a dedicated variant-level stock triage workspace requires its own API/query contract and is distinct from physical stock counting (`WP-INV-01`).
- **Available options:**
  - **Option A:** Keep `DEC-001` Option A (Products stock tools + Overview snapshot + `Inventory Movements` ledger) permanently.
  - **Option B:** Define a separate future Work Package (`WP-INV-02`, post-MVP) for a dedicated stock-level workspace.
- **Recommended option:** Keep **Option A** for MVP; evaluate **Option B** (`WP-INV-02` as a conditional future candidate, not an approved/active WP) only if catalog scale requires it.
- **Impact:** Feature `INV-009`; conditional future `WP-INV-02` (explicitly separate from `WP-INV-01` Physical Stock Counting & Reconciliation and `WP-SCALE-01` Multi-Location/Suppliers, and excluded from MVP and P1/P2 delivery totals).

### `DEC-021` — Delivery ETA / Time Windows
- **Status:** `PENDING OWNER APPROVAL`
- **Question:** Should RetailFlow support estimated delivery timeframes or scheduled delivery windows per zone/store, and are they informational estimates or SLA commitments?
- **Why it matters:** Current flat-fee `DeliveryZone` contracts (`DEC-005`) have no ETA or time-window fields; displaying unbacked ETAs would mislead shoppers at Checkout.
- **Available options:**
  - **Option A:** Do not expose delivery ETA/windows in current wave.
  - **Option B:** Informational min/max delivery days or hours per zone (`WP-DEL-01`).
  - **Option C:** Scheduled delivery time-slot capacity management.
- **Recommended option:** **Option A** for MVP; **Option B** if requested in `WP-DEL-01`.
- **Impact:** Feature `FUL-009`; Work Package `WP-DEL-01`.

### `DEC-022` — PDF Export Scope & Rendering
- **Status:** `PENDING OWNER APPROVAL`
- **Question:** Should `WP-MD-12` (Operational/Business Reports) support server-generated PDF exports in addition to CSV, or CSV + existing browser-print packing slip (`ORD-013`) only?
- **Why it matters:** Server-side PDF generation adds rendering dependencies, Arabic/RTL font embedding, and async job complexity not required for CSV exports. **PDF reporting/export (`RPT-008`) is strictly distinct from statutory tax/VAT invoicing (`FIN-007` / `DEC-018`) and does not authorize a tax invoice engine.**
- **Available options:**
  - **Option A:** CSV export only (plus existing browser-print packing slip `ORD-013`); defer server PDF exports.
  - **Option B:** Add server-side RTL-capable PDF report export in a separate `WP-MD-12` phase.
- **Recommended option:** **Option A** for initial `WP-MD-12` delivery.
- **Impact:** Feature `RPT-008`; Work Packages `WP-MD-12`, `WP-MD-10` (does not affect `FIN-007` / `DEC-018`).

### `DEC-023` — External Integrations & Header Navigation
- **Status:** `PENDING OWNER APPROVAL`
- **Question:** Should the Merchant Dashboard expose an `Integrations` entry in header utilities or settings, and which external systems (if any) are in scope?
- **Why it matters:** No external integration endpoints, webhooks, or provider adapters exist in `MerchantEndpoints.cs`. Adding an `Integrations` link without real capabilities violates the "no dead navigation" rule.
- **Available options:**
  - **Option A:** Exclude `Integrations` from navigation until a concrete external integration WP (e.g., `WP-DEL-02` carriers or payment gateway) is approved.
  - **Option B:** Define a dedicated Integrations hub specification after provider selection.
- **Recommended option:** **Option A**.
- **Impact:** Feature `SHL-012`; Header Utilities navigation.

---

## 3. Explicitly Excluded Capabilities (Current Wave)

The following must **not** appear in navigation, placeholders, or "coming soon" dead controls until their backing Domain, API, security, and test contracts exist:

- Dedicated stock-level Inventory route/page (`DEC-001`, `DEC-020`).
- Dedicated Analytics / Reports center, CSV exports, and PDF exports (`WP-MD-12`, `DEC-022`).
- Discounts, coupons, loyalty points, and gift cards (`WP-MKT-01`, `DEC-015`).
- Merchant Staff, Roles & Permissions UI, Store Switcher, and Integrations hub (`WP-SEC-01`, `DEC-017`, `DEC-023`).
- Persistent Notification Bell / Inbox (`WP-MD-11`, `DEC-014`) and Global Cross-Entity Search (`SHL-009`).
- Customer Notes, Tags, Segments, CRM editing, and Guest profiles (`WP-CUS-01`, `DEC-004`, `DEC-019`).
- COD Cash Reconciliation Ledger, Online Card Gateways, Payouts, and Tax Invoices (`WP-FIN-01`, `DEC-002`, `DEC-009`, `DEC-018`).
- Customer Returns, Exchanges, and Refund Records (`WP-RET-01`, `DEC-008`).
- Saved Views and Bulk Order/Product Actions (`WP-MD-10`, `WP-MD-13`, `DEC-011`, `DEC-012`).
- Delivery ETA windows (`DEC-021`), Multi-warehouse / Suppliers / Purchase Orders (`WP-SCALE-01`), and Carrier/Driver APIs (`WP-DEL-02`).
