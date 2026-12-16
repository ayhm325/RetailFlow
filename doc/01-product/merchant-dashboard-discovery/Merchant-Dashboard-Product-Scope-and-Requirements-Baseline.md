# RetailFlow — Merchant Dashboard Product Scope and Requirements Baseline

**Document type:** Authoritative Product Scope, Information Architecture & Requirements Baseline  
**Version:** 1.0  
**Date:** 16 December 2026  
**Repository:** `ayhm325/RetailFlow`  
**Branch / Local & Remote HEAD:** `feature/merchant-dashboard-completeness` @ `134f81509ea62e3eed70efbf1ae9d1324ac17703`  
**Local Working-Tree Note:** Local `HEAD` matches `origin/feature/merchant-dashboard-completeness` (`134f81509ea62e3eed70efbf1ae9d1324ac17703`). Tracked repository files are clean; only the three canonical discovery documents (`Merchant-Dashboard-Product-Scope-and-Requirements-Baseline.md`, `Merchant-Dashboard-Feature-Status-Matrix.md`, `Merchant-Dashboard-Owner-Decisions.md`) exist locally as untracked files. Historical `WP-MD-01..07` implementation records and `WP-MD-08` (*Final E2E, TLS & Production Readiness Closure* in `Merchant-Dashboard-Full-Audit-and-Recovery-Plan.md`) remain preserved under `doc/01-product/merchant-dashboard-discovery/`.  
**Governing Methodology:** [RetailFlow_Engineering_Methodology_v1.5.md](../../../RetailFlow_Engineering_Methodology_v1.5.md)  
**Companion Canonical Documents:**
- [Merchant-Dashboard-Feature-Status-Matrix.md](./Merchant-Dashboard-Feature-Status-Matrix.md) (132 stable feature IDs across 15 domains)
- [Merchant-Dashboard-Owner-Decisions.md](./Merchant-Dashboard-Owner-Decisions.md) (approved boundaries `DEC-001..DEC-007` and open owner decisions `DEC-008..DEC-023`; 23 total decisions)

---

## 0. Purpose, Authority, and Non-Negotiable Invariants

This document defines the complete target **RetailFlow Merchant Dashboard** product scope, information architecture, operational workflows, metrics dictionary, backend dependencies, and prioritized roadmap **before** further implementation waves begin.

### 0.1 Source Authority Order
1. Current implemented source code, API contracts, Domain rules, persistence/migrations, and tests at `134f815`.
2. Accepted ADRs (`ADR-001..010`, `ADR-FE-001..006`) and explicitly approved Owner Decisions (`DEC-001..DEC-007`).
3. This Product Scope & Requirements Baseline and its companion Feature Status Matrix and Owner Decisions Register.
4. Historical discovery snapshots (`0db2d468`, `30fe743`, `a278374`, `a31435c`), retained for audit trail only.
5. External e-commerce references (Shopify Admin, WooCommerce Analytics, BigCommerce BigDesign), used strictly for UX/IA comparison — never as RetailFlow requirements or state models.

### 0.2 Protected Boundaries
- RetailFlow is **COD-first** for MVP (`ADR-007` / `DEC-002`). COD order value, COD awaiting collection, COD collected, cash reconciliation, refunds, and settlement are distinct concepts.
- **Inventory Option A (`DEC-001`):** Product/Variant stock tools + Overview aggregate snapshot + `Inventory Movements` ledger constitute the approved MVP Inventory experience. No dedicated stock-level Inventory workspace exists in MVP.
- **Store/Tenant Isolation:** Every query, mutation, search, profile, future export, notification, and background job is bound to the server-resolved `StoreId` (`StoreResolutionEndpointFilter` + `TenantClaimMatchEndpointFilter`).
- **Backend Authoritative Controls:** `MerchantOwner` authorization, mandatory TOTP MFA, cookie/ticket auth, `X-CSRF: 1` + `Origin`, `no-store` caching, `If-Match` ETag concurrency, idempotency keys, Cart/Checkout, Order transitions, and Inventory reservation invariants (`OnHand >= Reserved`) remain backend-enforced and unchanged.
- **No Fake UI:** Controls without real Domain/API/permission support must not be rendered as active features or placeholders.

---

## 1. Product Vision and Merchant Jobs-to-be-Done (JTBD)

RetailFlow's Merchant Dashboard is an **operational command workspace** for store owners running COD-first commerce in Arabic (RTL) and English (LTR).

| JTBD ID | Merchant Job-to-be-Done | Desired Outcome | Frequency | Primary Workspace(s) | Completion Evidence |
|---|---|---|---|---|---|
| `JTBD-01` | Understand store health and urgent operational work | Identify sales performance, delayed/pending orders, and stock risks within seconds | Daily / Continuous | `overview` | Period KPIs, Action Center, 3D Order Pipeline, and Inventory Snapshot match backend state |
| `JTBD-02` | Process orders from confirmation to fulfillment and COD collection | Confirm/reject pending orders, advance preparation/delivery/pickup, and record COD collection safely | Continuous | `orders` | Order transitions succeed with `If-Match`, zero invalid transitions, and accurate history |
| `JTBD-03` | Resolve failed deliveries and post-dispatch exceptions | Correct delivery addresses, retry within limits, cancel safely, and resolve item stock disposition | Daily / As needed | `orders` | Failed-delivery recovery panel enforces correction before retry and records `InventoryAdjustment` |
| `JTBD-04` | Manage product catalog, variants, pricing, and media | Create/publish/archive products, manage option/SKU matrices, categories, brands, and image URLs | Daily / Weekly | `products`, `categories`, `brands` | Validated forms, unique SKUs, usage-guarded deletes, and storefront parity |
| `JTBD-05` | Control stock without breaking order reservations | Inspect `OnHand`/`Reserved`/`Available`, adjust stock safely, and audit physical movements | Daily | `products`, `inventory-movements`, `overview` | `OnHand >= Reserved` enforced; physical deltas separated from reservation holds |
| `JTBD-06` | Understand registered customers and order histories | Look up store-scoped customers via PII-safe search and inspect their order history | Weekly / Support | `customers` | `POST /customers/search` keeps PII out of URLs; profile shows read-only orders |
| `JTBD-07` | Configure store identity, fulfillment modes, and delivery fees | Maintain store branding, addresses, delivery/pickup toggles, low-stock threshold, and flat-fee zones | Setup / Occasional | `settings`, `zones` | Checkout honors enabled zones/fees and store fulfillment options |
| `JTBD-08` | *(Future P1)* Reconcile collected COD cash and cash sessions | Track who collected cash, handover amounts, and day-end variances without conflating with sales | Daily close | `finance` *(Proposed)* | Immutable COD collection ledger and closed cash sessions (`WP-FIN-01`) |
| `JTBD-09` | *(Future P1)* Review trustworthy reports and export data | Analyze sales, orders, inventory, and export filtered CSVs safely | Weekly / Monthly | `reports` *(Proposed)* | Report totals reconcile with metric dictionary; exports authorized & formula-safe (`WP-MD-12`) |
| `JTBD-10` | *(Future P1/P2)* Act on durable alerts, audit history, returns, promos, and staff RBAC | Receive persistent alerts, review immutable audit logs, handle returns, run promos, and delegate to staff | Conditional | `notifications`, `activity`, `returns`, `discounts`, `team` *(Proposed)* | Enabled only after dedicated Domain/API/Security WPs pass DoR |

---

## 2. Complete Target Information Architecture

### 2.1 Current vs Target Workspace Map

The current application implements **9 top-level routes** under `/s/:slug/merchant/:section`. Detail, edit, variant, media, packing-slip, and movement-inspection flows are intentionally implemented as **dialogs or in-route subviews** to avoid navigation bloat.

| Nav Group | Order | Domain / Route | Surface Type | Current Status (`134f815`) | Target Class | Rules & Exclusions |
|---|---:|---|---|---|---|---|
| **Workspace** | 1 | `overview` (`MerchantOverviewSection`) | Top-level route | `IMPLEMENTED — SOURCE VERIFIED` | `MVP CORE` | Default landing route; houses Action Center, KPIs, Chart, 3D Pipeline, COD & Inventory Snapshots, Top Products, Recent Orders |
| **Sales** | 2 | `orders` (`MerchantOrdersSection`) | Top-level route + Detail/Recovery/PackingSlip dialogs | `IMPLEMENTED — SOURCE VERIFIED` *(PII URL fix `LOCAL ONLY`)* | `MVP CORE` | Order Details stays a dialog unless bulk/deep-link requirements justify `/orders/:id` |
| **Sales** | 2b | `returns` *(Proposed)* | Future route or nested Sales tab | `NOT IMPLEMENTED — SEARCHED AND NOT FOUND` | `P2 — BUSINESS GROWTH` | Must not appear until `WP-RET-01` (`DEC-008`) separates customer returns (`RET-002..005`) from operational failed-delivery inventory disposition (`RET-001`) |
| **Catalog** | 3 | `products` (`MerchantProductsSection`) | Top-level route + Form/Variants/Media/Stock dialogs | `IMPLEMENTED — SOURCE VERIFIED` | `MVP CORE` | Houses product & variant stock adjustment (`DEC-001`) |
| **Catalog** | 4 | `categories` (`MerchantCategoriesSection`) | Top-level route + Create/Edit/Delete dialogs | `IMPLEMENTED — SOURCE VERIFIED` | `MVP CORE` | Usage-guarded delete; product-count drill-through to `products` |
| **Catalog** | 5 | `brands` (`MerchantBrandsSection`) | Top-level route + Create/Edit/Delete dialogs | `IMPLEMENTED — SOURCE VERIFIED` | `MVP CORE` | Card directory with 24/page local paging |
| **Inventory** | 6 | `inventory-movements` (`MerchantInventoryMovementsSection`) | Top-level route + Movement Detail dialog | `IMPLEMENTED — SOURCE VERIFIED` | `MVP CORE` | Movement ledger only (`DEC-001` Option A); no dedicated stock-level workspace in MVP (`INV-009` deferred under `DEC-020`) |
| **Inventory** | 6b | `stock-counts` *(Proposed)* | Future route under Inventory | `NOT IMPLEMENTED — SEARCHED AND NOT FOUND` | `P2 — BUSINESS GROWTH` | Stock counting & reconciliation (`INV-007`, `WP-INV-01`); distinct from a future stock-level workspace (`INV-009`, `DEC-020`) and multi-warehouse/suppliers (`INV-008`, `WP-SCALE-01`, `P3`) |
| **Customers** | 7 | `customers` (`MerchantCustomersSection`) | Top-level route + In-route Customer Profile view | `IMPLEMENTED — SOURCE VERIFIED` | `MVP CORE` | Read-only registered customers; notes/tags/segments/export deferred to `WP-CUS-01` (`P2`) |
| **Delivery** | 8 | `zones` (`MerchantDeliveryZonesSection`) | Top-level route + Create/Edit/Delete dialogs | `IMPLEMENTED — SOURCE VERIFIED` | `MVP CORE` | Flat-fee zones only; advanced rules (`WP-DEL-01`, `P2`) & carriers (`WP-DEL-02`, `P3`) deferred |
| **Finance** | 9 | `finance` *(Proposed)* | Future route (COD Ledger & Cash Reconciliation) | `NOT IMPLEMENTED` | `P1 — OPERATIONAL MATURITY` | Blocked by `DEC-009` & `WP-FIN-01`; no card gateway/payouts (`DEC-002`) |
| **Insights** | 10 | `reports` *(Proposed)* | Future route (Reports Center & Exports) | `NOT IMPLEMENTED` | `P1 — OPERATIONAL MATURITY` | Blocked by `DEC-010` & `WP-MD-12`; Overview remains the sole MVP analytics surface |
| **Promotions** | 11 | `discounts` *(Proposed)* | Future route (Discounts & Coupons) | `NOT IMPLEMENTED` | `P2 — BUSINESS GROWTH` | Blocked by `DEC-015` & `WP-MKT-01` |
| **Communication** | 12 | `notifications` *(Proposed)* | Header Inbox Drawer + Preferences | `NOT IMPLEMENTED` | `P1 — OPERATIONAL MATURITY` | Blocked by `DEC-014` & `WP-MD-11`; no fake bell count in header |
| **Store Management** | 13 | `settings` (`MerchantSettingsSection`) | Top-level route (5 independent settings cards + checklist) | `IMPLEMENTED — SOURCE VERIFIED` | `MVP CORE` | Branding, Addresses, Fulfillment Options, Badge Policy, Inventory Policy |
| **Store Management** | 14 | `activity` *(Proposed)* | Future route / Settings sub-tab (Activity History) | `NOT IMPLEMENTED` | `P1 — OPERATIONAL MATURITY` | Blocked by `WP-OPS-01` |
| **Store Management** | 15 | `team` *(Proposed)* | Future route (Staff, Roles & Permissions) | `NOT IMPLEMENTED` | `P2 — BUSINESS GROWTH` | Blocked by `DEC-017` & `WP-SEC-01` |
| **Header Utilities** | — | Global Search (`SHL-009`) / Store Switcher (`SHL-010`) | Header controls | `NOT IMPLEMENTED — SEARCHED AND NOT FOUND` | `CONDITIONAL` | Excluded from header until supported by backend contracts (`DEC-017`, `SHL-009`, `SHL-010`) |
| **Header Utilities** | — | External Integrations (`SHL-012`) | Header / Settings entry | `NOT IMPLEMENTED — SEARCHED AND NOT FOUND` | `DEFERRED / OUT OF SCOPE` | Unapproved future capability (`DEC-023`); no provider adapters or webhooks exist in `MerchantEndpoints.cs` |

---

## 3. Full Feature Catalogue

The complete **132-feature register** (`SHL-001..012`, `OVR-001..014`, `ORD-001..019`, `CAT-001..014`, `INV-001..009`, `CUS-001..008`, `FUL-001..009`, `FIN-001..007`, `RET-001..005`, `RPT-001..008`, `MKT-001..004`, `NOT-001..004`, `AUD-001..003`, `SET-001..008`, `SEC-001..008`) with four-axis classification (Implementation Status, Product Requirement Class, Implementation Surface, Remaining Dependency), source evidence, and target WP is maintained canonically in [Merchant-Dashboard-Feature-Status-Matrix.md](./Merchant-Dashboard-Feature-Status-Matrix.md).

### 3.1 Operational Contract Rules Across All Features
- **State-Dependent Actions:** Action visibility and enablement derive from Domain state + store capability + `MerchantOwner` role; backend re-validates every command.
- **Optimistic Concurrency:** All stateful mutations on Orders, Products, Variants, Inventory, Categories, Brands, Delivery Zones, and Store Settings send `If-Match: "<version>"`. On `409`/`412`, the UI displays `ConcurrencyConflictBanner`, preserves unsaved user edits where applicable, and offers explicit reload/refresh rather than silent overwrite.
- **Idempotency:** Retry-sensitive mutations (`POST /orders/{id}/delivery/retry`) send `Idempotency-Key` and disable duplicate submission while pending.
- **Error & Empty States:** Every list/widget distinguishes `Loading` (skeleton), `Initial Empty` (no records in store), `Filtered Empty` (no results matching filters + Clear action), `Error` (actionable message + safe Retry), `Forbidden (403)`, and `Unauthenticated / MFA Required`. Never render `0` for a failed/unavailable metric.

---

## 4. Page-by-Page Requirements

### 4.1 `overview` — Operational Command Center (`MerchantOverviewSection`)
- **Purpose:** Answer: (1) How is the store performing in the selected period? (2) What needs attention now? (3) How are orders/COD moving? (4) Are there stock risks?
- **Information Hierarchy:**
  1. Hero Header + Store Readiness Badges (`Physical/Online`, `Delivery`, `Pickup`) + Store Timezone & Server `generatedAtUtc` + Comparison Toggle (`previous_period` / `none`) + Date Presets (`today`, `yesterday`, `last7`, `last30`, `last90`, `custom`) + Refresh.
  2. 4 Primary KPI Cards (`Confirmed Product Sales`, `Confirmed Orders`, `Average Order Value`, `Units in Confirmed Orders`) with formula tooltips and `—` on `error` or `confirmedOrders === 0` (AOV).
  3. `Action Center` (`MerchantActionCenterCard`): prioritized queues with severity, age, count, reason, and direct drill-through to filtered Orders or Order Details.
  4. `Sales Performance` (`MerchantSalesAreaChart` with `sales`/`orders` metric toggle and accessible data table) + `Order Pipeline` (`MerchantOrderPipelineCard` separating Commercial, Fulfillment, and Payment dimensions).
  5. `COD Operational Snapshot` (explicitly labeled operational tracking, separate from Product Sales).
  6. `Inventory Snapshot & Recent Stock Movements` (`MerchantInventoryAndMovementsCards`: `OnHand`, `Reserved`, `Available`, published product counts vs threshold, recent physical `OnHand` movements).
  7. `Recent Orders` (top 5, direct Order Details modal) + `Top Performing Products` (`By Units` / `By Value` ranking).
- **Acceptance Criteria:** Changing date range updates all period-aware widgets atomically; `summarySlice.error && !summary` renders `SectionErrorState` and `—` in KPIs (never `0`).

### 4.2 `orders` — Sales & Fulfillment Workbench (`MerchantOrdersSection`)
- **Purpose:** Find any store order, inspect its 3 status dimensions, and execute valid lifecycle/recovery/COD actions.
- **Hierarchy:** `MerchantPageHeader` → Quick-View Filter Tabs (`All`, `Pending Confirmation`, `Awaiting COD`, `Failed Delivery`) + Search (`POST /orders/search`) + `Order created` Date Range (store timezone → half-open UTC) + 5 Status/Mode/Disposition Filters + `MerchantActiveFilterChips` → Orders Table (desktop) / Cards (compact) → `MerchantPagination` (`pageSize=20`).
- **Safe URL State (`WP08-001`):** `q` is **never** read from or written to `window.location.search`; legacy `?q=` is stripped via `history.replaceState` on mount and `popstate`. Only `orderStatus`, `fulfillmentStatus`, `fulfillmentMode`, `paymentStatus`, `hasPendingDisposition`, `fromDate`, `toDate`, and `page` sync to URL.
- **Detail & Actions (`MerchantOrderDetailDialog`, `MerchantOrderRecoveryPanel`, `MerchantOrderPackingSlip`):** Shows line items, variants/SKUs, authoritative subtotal/delivery/total, COD due/collected, persisted history timeline, customer/delivery cards, and state-guarded actions (`confirm`, `reject`, `advanceFulfillment`, `collectPayment`, `updateDeliveryDestination`, `resolveDeliveryCorrection`, `retryDelivery`, `cancelOrderByMerchant`, `resolveInventoryDisposition`).
- **Future P1 (`WP-MD-10`):** Server-side deterministic sorting (`ORD-014`), store-scoped saved views (`ORD-015`), non-mutating bulk export/print (`ORD-016`), and safe CSV export (`ORD-017`).

### 4.3 `products` — Catalog & Stock Management (`MerchantProductsSection`)
- **Purpose:** Manage products, publication lifecycle, variants/SKUs, media URLs, and product/variant stock.
- **Hierarchy:** `MerchantPageHeader` (`New Product` primary action) → Search (`q`) + Status (`Draft`/`Published`/`Archived`) + Availability (`InStock`/`LowStock`/`OutOfStock`) + Category + Brand + Reservations (`hasReservations`) + `MerchantActiveFilterChips` → Products Table/Cards → `MerchantPagination` (`pageSize=20`).
- **Dialogs:** `MerchantProductFormDialog` (identity, pricing, compare-at, specs, warranty, featured), `MerchantProductVariantsDialog` (options, combinations, unique SKUs, per-variant `PUT .../variants/{variantId}/inventory`), `ProductMediaDialog` (URL add/remove/sort/alt), `MerchantProductInventoryAndArchiveDialogs` (`PUT .../inventory`, archive/publish/draft).
- **Acceptance Criteria:** Variant-managed products distinguish per-variant stock from aggregate totals; `OnHand < Reserved` returns `409` conflict feedback without mutating local state.

### 4.4 `categories` — Category Hierarchy (`MerchantCategoriesSection`)
- **Purpose:** Manage store categories, parent-child hierarchy, sort order, and active state.
- **Behavior:** Search + active/inactive filter; create/edit/delete dialogs (`If-Match`); delete guarded when products or child categories reference the category; product count navigates to `products?categoryId=...`.

### 4.5 `brands` — Brand Directory (`MerchantBrandsSection`)
- **Purpose:** Manage store brands (`name`, `slug`, `logoUrl`, `description`, `sortOrder`, `isActive`).
- **Behavior:** Search + active/inactive filter; 24/page client-side pagination; create/edit/delete dialogs (`If-Match`); usage-guarded delete; product count navigates to `products?brandId=...`.

### 4.6 `inventory-movements` — Physical Stock Movement Ledger (`MerchantInventoryMovementsSection`)
- **Purpose:** Read-only audit ledger of physical `OnHand` stock changes (`InitialStock`, `ManualIncrease`, `ManualDecrease`, `OrderCommitted`, `WriteOffDamaged`, `WriteOffLost`).
- **Hierarchy:** `MerchantPageHeader` (with `Manage Stock Levels` link to `products`) → Search + `Movement date` range + Product selector (incremental 50-item load) + Operation Type filter + `MerchantActiveFilterChips` → Movements Table/Cards → `MerchantPagination` (`pageSize=20`) → Movement Detail Dialog + Linked Order Detail Dialog.
- **Approved Scope (`DEC-001`):** Remains a ledger; does **not** become a stock-level list workspace in MVP.

### 4.7 `customers` — Registered Customer Directory (`MerchantCustomersSection`)
- **Purpose:** Read-only directory and profile view of store-scoped registered customers.
- **Hierarchy:** Directory (`GET /customers` / `POST /customers/search`, `hasOrders`, `isActive`, `MerchantActiveFilterChips`, `MerchantPagination`) → In-route Profile View (Account identity/status, Activity summary, Paginated Order History with `MerchantPagination` and Order Detail dialog).
- **Privacy:** Search text (`q`) is transient in React state and **never** serialized into the URL.

### 4.8 `zones` — Delivery Zones (`MerchantDeliveryZonesSection`)
- **Purpose:** Manage flat-fee delivery zones (`name`, `flatFee`, `isEnabled`, `orderCount`) used by Checkout.
- **Hierarchy:** `MerchantPageHeader` (`New Zone`) → Search + Status filter + `MerchantActiveFilterChips` → Table/Cards → `MerchantPagination` (20/page) → Create/Edit/Delete dialogs (`If-Match`, delete blocked if `orderCount > 0`, checkout parity note).

### 4.9 `settings` — Store Configuration (`MerchantSettingsSection`)
- **Purpose:** Manage store branding, public/fulfillment addresses, delivery/pickup availability, product badge policy, and inventory low-stock threshold, plus a derived Store Setup Readiness Checklist.
- **Behavior:** Independent section saves (`PUT /branding`, `/addresses`, `/fulfillment-options`, `/badge-policy`, `/inventory-policy`) with `If-Match` concurrency and unsaved-change preservation on `412`.

### 4.10 Candidate Future Workspaces (Not Implemented — Separate Future WPs)
- **`reports` (`WP-MD-12`, P1 Phase 1 / P2 Phase 2):** Shared report header, period/comparison controls, metric definitions, chart, sortable/paginated table, and authorized CSV export (`RPT-004`). Server-generated PDF export (`RPT-008`) is unapproved future scope (`DEC-022`).
- **`finance` (`WP-FIN-01`, P1):** COD collection ledger, cash sessions, day-end reconciliation, and immutable adjustment entries.
- **`notifications` (`WP-MD-11`, P1):** Header drawer + unread badge + preferences backed by durable SQL outbox.
- **`activity` (`WP-OPS-01`, P1):** Filterable merchant activity ledger backed by durable audit events.
- **`returns` (`WP-RET-01`, P2), `discounts` (`WP-MKT-01`, P2), `team` (`WP-SEC-01`, P2):** Enabled only after respective Domain/API/Security WPs pass Definition of Ready.

---

## 5. Workflow Catalogue

| Workflow ID | Workflow | Actor & Permission | Preconditions | Normal Path & State Transitions | Error / Concurrency / Idempotency |
|---|---|---|---|---|---|
| `WF-01` | New Order Review | `MerchantOwner` | Order `Pending` | View in `orders` → Open Detail → `Confirm` (`Pending → Confirmed`) or `Reject` with required reason (`Pending → Rejected`, releases `Reserved`) | `If-Match` required; `409`/`412` refreshes order; blank reason blocked (`400`) |
| `WF-02` | Fulfillment Progression | `MerchantOwner` | Order `Confirmed` | `Unfulfilled → Preparing → OutForDelivery/ReadyForPickup → Delivered/PickedUp` via `POST /fulfillment` | `If-Match` required; invalid transitions rejected by Domain (`409`) |
| `WF-03` | Failed Delivery Recovery | `MerchantOwner` | `OutForDelivery` | Mark `Failed` (reason code + note) → If address flag, `PUT /delivery/destination` + `POST /delivery/correction` → `POST /delivery/retry` (max 3 attempts) | `retryDelivery` requires `Idempotency-Key` + `If-Match`; blocked before correction resolved |
| `WF-04` | COD Payment Collection | `MerchantOwner` | `Delivered` or `PickedUp`, `PaymentStatus=Pending` | `POST /collect-payment` → `PaymentStatus=Collected`, `OrderStatus=Completed`, commits stock (`OrderCommitted` ledger entry) | `If-Match` required; prevents double collection |
| `WF-05` | Failed/Cancelled Inventory Disposition | `MerchantOwner` | `hasPendingDisposition=true` | Open Recovery Panel → Assign per-item `Restockable` / `Damaged` / `Lost` → `POST /inventory-disposition/resolve` | `If-Match` required; writes `InventoryAdjustment` ledger atomically |
| `WF-06` | Product & Variant Lifecycle | `MerchantOwner` | Authenticated store | Create `Draft` → Edit details/specs/media → Edit options/variants/SKUs (`PUT /variants`) → `Publish` / `MoveToDraft` / `Archive` | Unique SKU constraint; `If-Match` on updates and state transitions |
| `WF-07` | Stock Adjustment | `MerchantOwner` | Product or Variant exists | Open stock dialog → Set `OnHand` → `PUT /inventory` or `PUT .../variants/{id}/inventory` | Rejects `OnHand < Reserved` (`409`); `If-Match` required; logs physical movement |
| `WF-08` | Category / Brand / Zone CRUD | `MerchantOwner` | Authenticated store | Create/Edit/Enable/Disable/Delete | `If-Match` on update/delete; delete blocked when referenced (`orderCount > 0` / `productCount > 0`) |
| `WF-09` | Customer Lookup | `MerchantOwner` | Authenticated store | `POST /customers/search` (transient `q`) → Select customer → View profile & paged order history | Store-scoped; no PII in URL |
| `WF-10` | Store Settings Update | `MerchantOwner` | Authenticated store | Edit Branding / Addresses / Fulfillment / Badges / Inventory Policy → Save section | `If-Match` (`SettingsVersion`/`StoreVersion`); `412` preserves edits for review |
| `WF-11` | *(Proposed)* Returns, COD Reconciliation, Promos, Reports, Notifications, Staff RBAC | `MerchantOwner` / Future Staff | Future WPs | Defined in `WP-RET-01`, `WP-FIN-01`, `WP-MKT-01`, `WP-MD-12`, `WP-MD-11`, `WP-SEC-01` | Not implemented; gated on Owner Decisions `DEC-008..DEC-017` |

---

## 6. Metrics Dictionary and Financial Semantics

| Metric ID | Display Name | Exact Formula / Source | Date Basis | Included / Excluded States | Currency & Precision | Zero / Null / Error Behavior |
|---|---|---|---|---|---|---|
| `METRIC-CPS` | **Confirmed Product Sales** | `SUM(OrderItem.UnitPrice × OrderItem.Quantity)` (`MerchantSalesKpisDto.ConfirmedProductSales`) | `Order.CreatedAtUtc` in store `TimeZoneId` (`[StartUtc, EndUtcExclusive)`) | Included: `Confirmed`, `Completed`. Excluded: `Pending`, `Cancelled`, `Rejected`, and **delivery fees**. | Store `CurrencyCode` & `CurrencyMinorUnit` (e.g., 3 decimals for JOD) | `0` if no qualifying orders; `—` on API error; **never** relabel as `Net Sales` (`DEC-010`) |
| `METRIC-ORD` | **Confirmed Orders** | `COUNT(Orders)` (`MerchantSalesKpisDto.ConfirmedOrders`) | `Order.CreatedAtUtc` in store `TimeZoneId` | Included: `Confirmed`, `Completed`. Excluded: `Pending`, `Cancelled`, `Rejected`. | Integer | `0` if none; `—` on API error |
| `METRIC-AOV` | **Average Order Value (AOV)** | `ConfirmedProductSales ÷ ConfirmedOrders` (`MerchantSalesKpisDto.AverageOrderValue`) | Same as `METRIC-CPS` | Denominator = `ConfirmedOrders`; **explicitly excludes delivery fees** | Store `CurrencyCode` & `CurrencyMinorUnit` | Displays `—` when `ConfirmedOrders === 0` or on API error |
| `METRIC-UNIT` | **Units in Confirmed Orders** | `SUM(OrderItem.Quantity)` (`MerchantSalesKpisDto.UnitsInConfirmedOrders`) | Same as `METRIC-CPS` | Same as `METRIC-CPS` | Integer | `0` if none; `—` on API error |
| `METRIC-PIPE` | **Order Pipeline (3D)** | `MerchantOrderPipelineDto` (`Commercial`, `Fulfillment`, `Payment` counts) | Current live order state (all-time active/historical snapshot) | **Three independent dimensions** (`Commercial`, `Fulfillment`, `Payment`); **must not be added together** or merged into one badge | Integer | Skeleton while loading; error alert on failure |
| `METRIC-COD-EXP` | **Confirmed Unpaid COD Exposure** | `SUM(Order.Total)` where `OrderStatus == Confirmed && PaymentStatus == Pending` (`MerchantOverviewService.BuildOrderSnapshots:L809-L814`) | Current snapshot (all-time, store-wide) | Includes delivery fees (`Order.Total`); **not** limited to delivered/picked-up orders; excludes `Pending`/`Cancelled`/`Rejected`/`Collected` | Store `CurrencyCode` | Operational exposure only; **not** accounting receivable; **must not** be added to `METRIC-COD-AWAIT` |
| `METRIC-COD-AWAIT` | **COD Awaiting Collection** | `AwaitingCodOrderCount` (`COUNT`) & `AwaitingCodOrderTotal` (`SUM(Order.Total)`) where `OrderStatus == Confirmed && PaymentStatus == Pending && (FulfillmentStatus == Delivered \|\| FulfillmentStatus == PickedUp)` (`MerchantOverviewService.BuildOrderSnapshots:L830-L845`) | Current snapshot (all-time, store-wide) | **Subset of `METRIC-COD-EXP`** (includes delivery fees in `Order.Total`); **must NOT be added to `METRIC-COD-EXP`** (would double-count delivered/picked-up unpaid orders) | Integer count / Store `CurrencyCode` & `CurrencyMinorUnit` | `0` / `0` if none; operational tracking only |
| `METRIC-COD-COL` | **COD Collected** | `CollectedOrderCount` (`COUNT`) & `CollectedTotal` (`SUM(Order.Total)`) where `PaymentStatus == Collected` (`MerchantOverviewService.BuildOrderSnapshots:L879-L883`) | Current snapshot (all-time, store-wide) | Rows grouped by `PaymentStatus == Collected` without extra `OrderStatus`/`FulfillmentStatus` filters in that branch (includes delivery fees in `Order.Total`) | Integer count / Store `CurrencyCode` | Operational collection total; **not** bank settlement or cash reconciliation ledger |
| `METRIC-INV` | **Inventory Snapshot (`OnHand` / `Reserved` / `Available` & Alerts)** | See **§6.1 Verified Inventory Snapshot Implementation** (`MerchantOverviewService.cs:L96-L195`). Per-record: `InventoryItem.Available = OnHand - Reserved`. Dashboard aggregates sum across **all** store products (`Published` + `Draft` + `Archived`). | Current live inventory state | `totalOnHandUnits` & `totalReservedUnits` sum all variant/non-variant `InventoryItems`; `totalAvailableUnits` sums **active** variants only (for variant products) + non-variant items. Alert counts exclude `Archived` (`outOfStockCount`/`lowStockCount`) or include `Published` only (`published*Count`). | Integer units / product counts | `totalAvailableUnits` does **not** necessarily equal `totalOnHandUnits - totalReservedUnits` when inactive variants hold stock; not a physical reconciliation tool |
| `METRIC-TOP` | **Top Performing Products** | `TopSellingProductDto` (`UnitsSold`, `Revenue = SUM(UnitPrice × Quantity)`) | `Order.CreatedAtUtc` in selected period | `Confirmed`, `Completed` orders; excludes delivery fees; sorted by `units` or `value` | Integer / Store `CurrencyCode` | Empty state if no qualifying sales; no profit/margin claims |
| `METRIC-CUST` | **Customer Confirmed Order Total** | `MerchantCustomerDto.ConfirmedOrderTotal` | All-time for customer in store | `Confirmed`, `Completed` orders (includes delivery fees) | Store `CurrencyCode` | Clearly labeled as order total, not cash settled |

### 6.1 Verified Inventory Snapshot Implementation (`MerchantOverviewService.cs:L96-L195` & `InventoryItemConfiguration.cs:L13-L73`)

1. **Per-record Inventory Item (`InventoryItem`):** `Available = OnHand - Reserved`.
2. **A. Numeric Aggregates (`productRows`, `Where(p => p.StoreId == storeId)`):**
   - **Variant-managed (`p.HasVariants == true`):**
     - `OnHand`: `p.InventoryItems.Where(i => i.VariantId != null).Sum(i => (int?)i.OnHand) ?? 0` (sums all variant inventory records regardless of whether variants are active or inactive).
     - `Reserved`: `p.InventoryItems.Where(i => i.VariantId != null).Sum(i => (int?)i.Reserved) ?? 0` (sums all variant inventory records regardless of active status).
     - `SellableAvailable`: `p.Variants.Where(v => v.IsActive && v.InventoryItem != null).Sum(v => (int?)(v.InventoryItem!.OnHand - v.InventoryItem.Reserved)) ?? 0` (**active variants with non-null `InventoryItem` only**).
   - **Non-variant (`p.HasVariants == false`):**
     - `OnHand`: `p.InventoryItems.Where(i => i.VariantId == null).Select(i => (int?)i.OnHand).FirstOrDefault() ?? 0`.
     - `Reserved`: `p.InventoryItems.Where(i => i.VariantId == null).Select(i => (int?)i.Reserved).FirstOrDefault() ?? 0`.
     - `SellableAvailable`: `p.InventoryItems.Where(i => i.VariantId == null).Select(i => (int?)(i.OnHand - i.Reserved)).FirstOrDefault() ?? 0`.
3. **B. Boolean Stock Predicates (`Any()`, not `FirstOrDefault()`):**
   - **`HasSellableStock`:**
     - **Variant-managed:** `p.Variants.Any(v => v.IsActive && v.InventoryItem != null && v.InventoryItem.OnHand > v.InventoryItem.Reserved)`.
     - **Non-variant:** `p.InventoryItems.Any(i => i.VariantId == null && i.OnHand > i.Reserved)`.
   - **`HasLowStockVariant`:**
     - **Variant-managed:** `p.Variants.Any(v => v.IsActive && v.InventoryItem != null && v.InventoryItem.OnHand > v.InventoryItem.Reserved && v.InventoryItem.OnHand - v.InventoryItem.Reserved <= lowStockThreshold)`.
     - **Non-variant:** `p.InventoryItems.Any(i => i.VariantId == null && i.OnHand > i.Reserved && i.OnHand - i.Reserved <= lowStockThreshold)`.
4. **C. Database Constraints (`InventoryItemConfiguration.cs`):**
   - **Unique filtered index (non-variant):** `UX_InventoryItems_StoreId_ProductId_Simple` on `(StoreId, ProductId)` with filter `[VariantId] IS NULL` — guarantees at most one non-variant `InventoryItem` per `(StoreId, ProductId)`, making `Any()` and `FirstOrDefault()` practically equivalent for non-variant rows even though the C# query uses two distinct expressions.
   - **Unique filtered index (variant):** `UX_InventoryItems_StoreId_VariantId` on `(StoreId, VariantId)` with filter `[VariantId] IS NOT NULL`.
   - **Variant relationship:** One-to-one `ProductVariant` FK (`FK_InventoryItems_ProductVariants_StoreId_ProductId_VariantId` on `(StoreId, ProductId, VariantId)`, `DeleteBehavior.Restrict`).
   - **Check constraints:** `CK_InventoryItems_OnHand_NonNegative` (`[OnHand] >= 0`), `CK_InventoryItems_Reserved_NonNegative` (`[Reserved] >= 0`), and `CK_InventoryItems_Reserved_NotExceed_OnHand` (`[Reserved] <= [OnHand]`).
5. **D. Dashboard Aggregate Totals & Product Status Populations:**
   - **Aggregate unit totals (`totalOnHandUnits`, `totalReservedUnits`, `totalAvailableUnits`):** Accumulated across **all** queried `productRows` (`Published`, `Draft`, and `Archived`). Because `SellableAvailable` filters to active variants while `OnHand`/`Reserved` do not, `totalAvailableUnits` is **not** guaranteed to equal `totalOnHandUnits - totalReservedUnits`.
   - **General alert counts (`p.Status != ProductStatus.Archived`):** Exclude `Archived` products; out-of-stock (`!p.HasSellableStock` → `outOfStockCount`) is evaluated **before** low-stock (`else if (p.HasLowStockVariant)` → `lowStockCount`).
   - **Published-only counters (`p.Status == ProductStatus.Published`):** `publishedOutOfStockCount`, `publishedLowStockCount`, and `publishedHealthyCount` include `Published` products only.
   - **Threshold rule:** `lowStockThreshold` is loaded from `settings.LowStockThreshold`, and low-stock requires positive sellable stock (`OnHand > Reserved`) and `Available <= lowStockThreshold`.
   - Preserves `DEC-001` Option A: this snapshot is an operational overview only, not a stock-level workspace or physical reconciliation tool.

### 6.2 Verified COD Operational Snapshot (`MerchantOverviewService.BuildOrderSnapshots:L771-L917`)

1. **All-Time Store-Wide Scope:** Unlike period-filtered sales KPIs (`METRIC-CPS`, `METRIC-ORD`, `METRIC-AOV`), all three COD snapshot metrics (`MerchantCodOperationalSnapshotDto`) aggregate across the store's all-time `orderStatusCounts` and include delivery fees (`Order.Total`).
2. **Subset Rule (`METRIC-COD-AWAIT` ⊆ `METRIC-COD-EXP`):** `AwaitingCodOrderTotal` (`OrderStatus == Confirmed && PaymentStatus == Pending && (FulfillmentStatus == Delivered || PickedUp)`) is strictly a subset of `ConfirmedUnpaidCodExposure` (`OrderStatus == Confirmed && PaymentStatus == Pending`). UI and reports **must never** add `METRIC-COD-AWAIT` to `METRIC-COD-EXP`.
3. **Operational vs. Accounting Boundary:** `CollectedTotal` (`PaymentStatus == Collected`) is an operational order-status total, not a cash-drawer session close, bank settlement, or refund-netted ledger (`WP-FIN-01` / `DEC-009`).

---

## 7. Search, Filters, Tables, Saved Views, Bulk Actions & Exports

| Workspace | Searchable Fields | PII Sensitivity | Transport | URL-Persisted Params | Transient Params | Pagination |
|---|---|---|---|---|---|---|
| `orders` | Order #, Customer phone | **High (Phone)** | `POST /orders/search` | `orderStatus`, `fulfillmentStatus`, `fulfillmentMode`, `paymentStatus`, `hasPendingDisposition`, `fromDate`, `toDate`, `page` | `q` (legacy `?q=` stripped via `replaceState`) | Server-side, 20/page (`MaxPageSize=50`) |
| `products` | Product name, SKU | Low (Catalog) | `GET /products` | `q`, `status`, `availabilityStatus`, `categoryId`, `brandId`, `hasReservations`, `page` | None | Server-side, 20/page (`MaxPageSize=50`) |
| `inventory-movements` | Product name, SKU, Order # | Low | `GET /inventory/movements` | `q`, `productId`, `operationType`, `fromDate`, `toDate`, `page` | None | Server-side, 20/page |
| `customers` | Name, Email, Phone | **High (PII)** | `POST /customers/search` | None (directory filter state is local) | `q`, `hasOrders`, `isActive`, `page` | Server-side, 20/page (orders: 10/page) |
| `categories` | Category name/slug | None | Client filter on `GET /categories` | None | `q`, `status` | Unpaged list |
| `brands` | Brand name/slug | None | Client filter on `GET /brands` | None | `q`, `status`, `page` | Client-side, 24/page |
| `zones` | Zone name | None | Client filter on `GET /delivery-zones` | None | `q`, `status`, `page` | Client-side, 20/page |

- **Saved Views, Bulk Actions, and CSV/PDF Exports:** None exist in current MVP contracts. Future CSV export implementations (`ORD-017`, `CAT-012`, `CUS-007`, `RPT-004` under `WP-MD-10`/`12`/`13`) require: store-scoped ownership (`DEC-011`), per-record eligibility/concurrency/partial-outcome reporting (`DEC-012`), authorized tenant-scoped streaming/jobs, row/size limits, audit events, and **OWASP CSV formula-injection mitigation** (neutralizing leading `=`, `+`, `-`, `@`, tab, CR). Server-generated PDF export (`RPT-008`) is unapproved future scope (`DEC-022`).

---

## 8. Cross-Cutting Experience Requirements

- **Shell & Navigation:** Grouped 9-route sidebar (`MerchantSidebar`), mobile drawer with focus restoration on `Escape`, breadcrumbs, and `MerchantEmptyState` for unknown sections.
- **RTL/LTR & Localization:** `Direction.Provider` driven by `useAppPreferences().isAr`; logical CSS (`ms-*`, `pe-*`, `start-*`); `<bdi dir="ltr">` for SKUs, order numbers, phone numbers, emails, and money amounts; `tabular-nums` on all numeric columns/KPIs.
- **Responsive Breakpoints:** Verified layout targets at `1440×900`, `1024×768`, `768×1024`, `390×844`, and `360×800` with zero horizontal page overflow and card fallbacks on compact viewports (`useCompactViewport`).
- **Accessibility (WCAG 2.2 AA Target):** Automated Axe-Core (`wcag2a/aa`, `wcag21a/aa`, `wcag22aa`) + keyboard `Tab`/`Shift+Tab`/`Enter`/`Space`/`Escape` + visible focus indicators + contrast `>= 4.5:1` (`--merchant-primary: #0e7a5a` with `#ffffff` = `5.32:1` locally). Manual screen-reader spot check remains required before claiming WCAG 2.2 AA conformance.
- **Resilience & Security:** `AbortController` on all fetch effects to prevent stale filter overwrites; `useStoreSession` tenant-scoped cache isolation; no tokens/secrets/PII in `localStorage` or URLs.

---

## 9. Backend and Data Dependency Register

| Area | Frontend Entry | API Endpoints (`/api/stores/{slug}/merchant...`) | DTOs / Contracts | Backend Services / Domain | DB Tables / Key Constraints | Gap Classification |
|---|---|---|---|---|---|---|
| Overview | `MerchantOverviewSection` | `GET /overview/summary` | `MerchantOverviewSummaryDto` | `MerchantOverviewService` | `Orders`, `OrderItems`, `Products`, `InventoryItems`, `StoreSettings` | Complete for MVP |
| Orders | `MerchantOrdersSection`, `MerchantOrderDetailDialog`, `MerchantOrderRecoveryPanel` | `GET /orders`, `POST /orders/search`, `GET /orders/{id}`, `/history`, `POST /confirm`, `/reject`, `/fulfillment`, `/collect-payment`, `/delivery/*`, `/cancel`, `/inventory-disposition/resolve` | `OrderDto`, `PagedOrdersResponse`, `OrderStatusHistoryDto` | `OrderService`, `Order`, `FulfillmentAttempt`, `InventoryAdjustment` | `Orders`, `OrderItems`, `FulfillmentAttempts`, `FulfillmentAttemptItems`, `InventoryAdjustments` (`RowVersion`) | `BACKEND/API GAP` for sort, saved views, bulk, export (`WP-MD-10`) |
| Catalog | `MerchantProductsSection`, `Categories`, `Brands`, `Variants`, `Media` | `GET/POST/PUT /products`, `/variants`, `/images`, `/publish`, `/move-to-draft`, `/archive`, `GET/POST/PUT/DELETE /categories`, `/brands` | `MerchantProductDto`, `MerchantCategoryDto`, `MerchantBrandDto` | `MerchantCatalogService`, `Product`, `ProductVariant`, `Category`, `Brand` | `Products`, `ProductVariants`, `ProductSkuRegistry`, `ProductImages`, `Categories`, `Brands` | `BACKEND/API GAP` / `EXTERNAL PROVIDER` for binary upload, CSV, bulk (`WP-MD-13`) |
| Inventory | `MerchantInventoryMovementsSection`, `Products` | `GET /inventory/movements`, `PUT /products/{id}/inventory`, `PUT .../variants/{id}/inventory`, `GET/PUT /inventory-policy` | `MerchantPagedInventoryMovementsDto`, `MerchantInventoryPolicyDto` | `MerchantCatalogService`, `InventoryItem` | `InventoryItems` (`OnHand >= Reserved`, `RowVersion`), `InventoryAdjustments` | `DEC-001` Option A approved; `WP-INV-01` (counting), `WP-SCALE-01` (warehouses), & `DEC-020` (stock-level workspace) separate future proposals |
| Customers | `MerchantCustomersSection` | `GET /customers/count`, `GET /customers`, `POST /customers/search`, `GET /customers/{id}`, `GET /customers/{id}/orders` | `MerchantCustomerDto`, `MerchantPagedCustomersDto` | `MerchantStoreService` | `AspNetUsers`, `Orders` (scoped by `StoreId`) | `BACKEND/API GAP` for notes/tags/segments/export (`WP-CUS-01`) |
| Delivery & Settings | `MerchantDeliveryZonesSection`, `MerchantSettingsSection` | `GET/POST/PUT/DELETE /delivery-zones`, `GET /settings`, `PUT /branding`, `/addresses`, `/fulfillment-options`, `/badge-policy` | `MerchantDeliveryZoneDto`, `MerchantStoreSettingsDto` | `MerchantStoreService`, `DeliveryZone`, `StoreSettings` | `DeliveryZones`, `Stores`, `StoreSettings` (`RowVersion`) | `BACKEND/API GAP` for advanced rules (`WP-DEL-01`) |

---

## 10. Decisions and Exclusions Register

See [Merchant-Dashboard-Owner-Decisions.md](./Merchant-Dashboard-Owner-Decisions.md) for the full register of **7 Approved Decisions** (`DEC-001..DEC-007`), **16 Unresolved Owner Decisions** (`DEC-008..DEC-023`, all `PENDING OWNER APPROVAL`), and **Explicit Current-Wave Exclusions**.

---

## 11. Prioritized Roadmap and Implementation Sequencing

### 11.1 Acyclic Work Package Dependency Graph (DAG)
- **Wave A (Foundation):** `WP-MD-00` → `WP-MD-09` *(formerly colliding `WP-MD-01`)*
- **Wave B (Operational Productivity — no financial ledger dependency):**
  - `WP-MD-00` → `WP-MD-10` *(Orders sort, saved views, safe export/bulk; formerly colliding `WP-MD-02`)*
  - `WP-MD-00` → `WP-MD-13` *(Catalog bulk, CSV import/export, media upload; formerly colliding `WP-MD-05`)*
  - `WP-MD-00` + `DEC-010` → `WP-MD-12 Phase 1` *(Operational Sales/Orders/Products/Inventory reports & CSV exports `RPT-001..004`, plus optional `P2` `RPT-006` after `P1` deliverables and PII/DoR review; formerly colliding `WP-MD-04`; **strictly independent of `WP-FIN-01`**)*
- **Wave C (Observability & COD Financial Ledger — independent of `WP-RET-01`):**
  - `WP-MD-00` + `DEC-009` → `WP-FIN-01` (COD collection ledger `FIN-004` & cash session/day-close reconciliation `FIN-005` domain/API foundation)
  - `WP-FIN-01` + `WP-MD-12 Phase 1` → `WP-MD-12 Phase 2` (`RPT-005` COD Collection & Reconciliation Report presentation, `P2` — separate optional reporting deliverable; **does not block `WP-MD-12 Phase 1`** and is not a `WP-FIN-01` acceptance blocker)
  - `WP-MD-00` + `DEC-014` → `WP-MD-11` *(Persistent notification center; formerly colliding `WP-MD-03`)*
  - `WP-MD-00` → `WP-OPS-01` (Persistent merchant activity history)
- **Wave D (Commercial Lifecycle Depth — acyclic downstream of `WP-FIN-01` `FIN-004` collection-evidence capability):**
  - `WP-FIN-01` *(specifically `FIN-004` collection-evidence reference capability; does not require `FIN-005` cash reconciliation)* + `DEC-008` → `WP-RET-01` (Customer-initiated returns `RET-002`, inspection `RET-003`, exchanges `RET-005`, and return-specific refund records & manual COD refund evidence `RET-004`; distinct from operational failed-delivery disposition `RET-001`; shared `FIN-004` ↔ `RET-004` integration contract **UNRESOLVED** pending design approval)
  - `WP-MD-00` + `DEC-019` → `WP-CUS-01` (Customer notes/tags/segments/export)
  - `WP-MD-00` + `DEC-015` → `WP-MKT-01` (Discounts & promotions)
  - `WP-MD-00` + `DEC-016` + `DEC-021` → `WP-DEL-01` (Advanced delivery rules & optional ETA)
- **Wave E (Scale & Enterprise):**
  - `WP-MD-00` → `WP-INV-01` (Physical stock counting & variance reconciliation; distinct from `DEC-020` stock-level workspace)
  - `WP-MD-00` + `DEC-017` → `WP-SEC-01` (Merchant staff RBAC)
  - `WP-INV-01` → `WP-SCALE-01` (Suppliers, purchase orders & multi-location inventory)
  - `WP-DEL-01` → `WP-DEL-02` (Carrier/driver integrations)

| Wave | WP ID | Title | Priority | Tier | Dependencies | Definition of Ready (DoR) Gate | Out of Scope |
|---|---|---|---|---|---|---|---|
| **A** | `WP-MD-00` | Baseline, CI & 9-Route E2E Release Gate | `P0` | Tier 3 | `WP-MD-01..07` historical baselines + `WP-MD-08` E2E/TLS closure | Resolve live E2E & SQL TLS gates (`WP-MD-08`); green CI on target SHA | New features |
| **A** | `WP-MD-09` | Workspace UX, Accessibility & Responsive Foundation | `P1` | Tier 2 | `WP-MD-00` | Human screen-reader spot check (`WP08-004`); `MerchantProductsSection` standalone test (`CAT-009`) | Visual rebrand |
| **B** | `WP-MD-10` | Orders Workbench Completeness (Sort, Saved Views, Safe Export/Bulk) | `P1` | Tier 2/3 | `WP-MD-00`, `DEC-011`, `DEC-012` | Owner approves `DEC-011` & `DEC-012`; per-order concurrency/idempotency design | Online returns |
| **B** | `WP-MD-12` | Operational Reports Center & Secure CSV Exports *(Phase 1: Operational; Phase 2: `RPT-005`)* | `P1` *(Phase 1)* / `P2` *(Phase 2)* | Tier 2/3 | `WP-MD-00`, `DEC-010` *(Phase 1 — independent of `WP-FIN-01`)*; `WP-FIN-01` + `WP-MD-12 Phase 1` *(Phase 2 `RPT-005` only)* | Owner ratifies metric dictionary (`DEC-010`); CSV formula-safety & async job design | PDF (`RPT-008`/`DEC-022`), Statutory Tax Invoices (`FIN-007`/`DEC-018`), COGS (`RPT-007`) |
| **B** | `WP-MD-13` | Catalog Productivity (Bulk, CSV Import/Export, Media Upload) | `P1` | Tier 2/3 | `WP-MD-00`, `DEC-013` | Owner selects storage provider (`DEC-013`); variant-matching & dry-run spec | Multi-warehouse |
| **C** | `WP-FIN-01` | COD Collection Ledger & Cash Reconciliation Foundation | `P1` | Tier 3 | `WP-MD-00`, `DEC-009` | Owner approves cash session & reconciliation semantics (`DEC-009`) | Card gateways / payouts / customer returns & return-refund lifecycle (`WP-RET-01`) / `RPT-005` report presentation |
| **C** | `WP-MD-11` | Persistent Notification Center & Outbox Delivery | `P1` | Tier 3 | `WP-MD-00`, `DEC-014` | Owner approves channels & transport (`DEC-014`); store-scoped outbox design | External chat/SMS without provider |
| **C** | `WP-OPS-01` | Persistent Merchant Activity History | `P1` | Tier 3 | `WP-MD-00` | Audit event catalog, redaction rules, and retention policy | PlatformAdmin logs |
| **D** | `WP-RET-01` | Customer Returns, Exchanges & Return-Specific Refund Records | `P2` | Tier 3 | `WP-FIN-01` *(collection-evidence reference only)*, `DEC-008` | Owner approves return window & refund policy (`DEC-008`) + shared collection-to-refund integration contract design | Automated card refunds |
| **D** | `WP-CUS-01` | Customer Management Lite (Notes, Tags, Segments, Export) | `P2` | Tier 2/3 | `WP-MD-00`, `DEC-019` | Privacy & PII retention review (`DEC-019`) | Guest identity merging |
| **D** | `WP-MKT-01` | Discounts & Promotions | `P2` | Tier 3 | `WP-MD-00`, `DEC-015` | Owner approves pricing/stacking rules (`DEC-015`); checkout snapshot design | Loyalty / gift cards |
| **D** | `WP-DEL-01` | Advanced Delivery Rules | `P2` | Tier 3 | `WP-MD-00`, `DEC-016`, `DEC-021` | Owner approves geography, threshold precedence & ETA policy (`DEC-016`, `DEC-021`) | GIS polygons |
| **E** | `WP-INV-01` | Physical Stock Counting & Variance Reconciliation | `P2` | Tier 3 | `WP-MD-00` | Count-session concurrency & ledger variance design | Multi-location, Stock-Level Workspace (`DEC-020`) |
| **E** | `WP-SEC-01` | Merchant Staff & Permissions (RBAC) | `P2` | Tier 3 | `WP-MD-00`, `DEC-017` | Owner approves role matrix (`DEC-017`); identity/session/MFA review | Multi-store switcher (`SHL-010`) |
| **E** | `WP-SCALE-01` | Suppliers, Purchase Orders & Multi-Location Inventory | `P3` | Tier 3 | `WP-INV-01` | Explicit business validation & architecture ADR | — |
| **E** | `WP-DEL-02` | Carrier / Driver Integrations | `P3` | Tier 3 | `WP-DEL-01` | Jordan carrier selection, SLA, and webhook security review | — |

### 11.2 WP-MD-12 Phase-Level Scope & Dependency Breakdown

> **Phase-Node Governance Note (`WP-FIX-06`):** `WP-MD-12` *(formerly colliding `WP-MD-04`)* is **one official Work Package**. `Phase 1` and `Phase 2` are internal delivery phases. Any `WP-MD-12-P1` / `WP-MD-12-P2` labels used in DAG analysis are descriptive **Phase Nodes** only — not separate official Work Package IDs — and do not increase the official Work Package count. Each phase retains its own Definition of Ready, dependency gate, and acceptance criteria.

| Phase | Included Features | Source Data & Backend Dependency | Metric / Decision Gate | Acceptance Criteria Summary |
|---|---|---|---|---|
| **Phase 1 (Operational Reports — independent of `WP-FIN-01`)** | `RPT-001` (Operational Sales by Period/Category/Product), `RPT-002` (Orders by 3D State), `RPT-003` (Inventory Availability & Movements), `RPT-004` (Secure CSV Export), plus **optional `P2` scope** `RPT-006` (Customer Acquisition & Activity) | Existing `Orders`, `OrderItems`, `Products`, `InventoryItems`, `InventoryMovements`, `Customers`; requires new store-scoped report/export endpoints in `MerchantEndpoints.cs` | `DEC-010` (`PENDING OWNER APPROVAL`); `RPT-006` remains `P2` (never promoted to `P1`), executes after `P1` deliverables `RPT-001..004`, and requires PII aggregation/privacy & authorization DoR | Tenant-isolated queries, store-timezone boundaries, CSV formula-injection neutralization, async job/size limits, and zero `Net Sales` relabeling |
| **Phase 2 (COD Reconciliation Reporting — downstream of `WP-FIN-01`)** | `RPT-005` (COD Collection & Reconciliation Report presentation, `P2`) | Consumes `WP-FIN-01` (`FIN-004` collection ledger & `FIN-005` cash session data) through the `WP-MD-12 Phase 1` reporting framework | `DEC-009` + `DEC-010` (`PENDING OWNER APPROVAL`) | Reconciles reported collected/variance totals against `WP-FIN-01` ledger entries without altering `WP-MD-12 Phase 1` delivery |

### 11.3 `WP-FIN-01` / `WP-RET-01` Ownership, Acceptance Gates & Integration Boundary

- **`WP-FIN-01` Owns:**
  - `FIN-004` (Immutable Per-Order COD Collection Ledger) + Collection Evidence Reference capability.
  - `FIN-005` (Cash Session / Day-Close Reconciliation).
  - Does **not** implement customer returns (`RET-002`, `RET-003`, `RET-005`) or return-specific refund records (`RET-004`).
- **`WP-RET-01` Owns:**
  - `RET-002` (Customer Return Requests), `RET-003` (Physical Inspection & Restock), `RET-005` (Exchanges), and `RET-004` (**Return-Specific Refund Records & Manual COD Refund Evidence**, gated by `DEC-008` `PENDING OWNER APPROVAL`).
  - Manual COD refund evidence is governed by pending owner policy (`DEC-008`); a Collection Evidence Reference does **not** imply a payment-provider integration, Online Refund Transfer, Card Gateway, or Automated Payout (`DEC-002`). Any future provider integration requires a separate approved scope and contract.
- **Separated Acceptance Gates (`FIN-004` vs `FIN-005`):**
  - **`FIN-004` Acceptance Gate (Collection Evidence Reference):** Minimum requirements for downstream consumption are: (1) verifiable proof of a recorded COD collection event, (2) a stable, immutable reference to the collection ledger record, (3) explicit binding to both `StoreId` and `OrderId`, and (4) validation rejecting invalid or cross-store references. *(No schema, entity, DTO, or API names are invented here.)*
  - **`FIN-005` Acceptance Gate (Cash Reconciliation):** Independent verification of cash session / day-close expected vs. counted cash, variance calculation, and immutable adjustment policies per `DEC-009`.
- **Evidence-Based Dependency Resolution (`FIN-004` ↔ `RET-004`):**
  1. `FIN-004` can conceptually produce a usable Collection Evidence Reference independently of `FIN-005`.
  2. `WP-RET-01` (`RET-004`) depends only on `FIN-004`'s Collection Evidence Reference capability — **not** on completion of `FIN-005`.
  3. `DEC-009` (`PENDING OWNER APPROVAL`) primarily governs `FIN-005` cash-session reconciliation policy, while also informing `FIN-004` collection ledger semantics; `DEC-008` and `DEC-009` both remain `PENDING OWNER APPROVAL`.
  4. **Contract Status:** No DTO, Domain entity, or API contract currently exists in `134f815` to share a Collection Evidence Reference across modules; therefore the `FIN-004` ↔ `RET-004` shared integration contract remains explicitly **`UNRESOLVED`** and requires design approval before `WP-RET-01` implementation.

### 11.4 Conditional Future Work Package Candidates (Excluded from Active P0–P3 Totals)
- **`WP-INV-02` (Conditional Future Candidate — `DEC-020` `PENDING OWNER APPROVAL`):** Dedicated variant-flattened, server-paged stock-level Inventory workspace (`INV-009`). Explicitly **not** an approved or active WP, **not** part of `WP-INV-01` (Physical Stock Counting & Reconciliation) or `WP-SCALE-01`, and **excluded** from current MVP and P1/P2 delivery totals until explicit owner approval and Definition of Ready.

### 11.5 Work Package Identity & Collision Resolution Register (`WP-DS-03`)

To preserve immutable historical traceability across `doc/01-product/merchant-dashboard-discovery/`, historical `WP-MD-01..08` identifiers retain their original implementation/audit identities, and all colliding future roadmap proposals are reassigned to genuinely unallocated `WP-MD-09..13` identifiers:

| Historical / Conflicting ID | Historical Scope & Provenance | Status of Historical Scope | Conflicting Proposed Scope | Correct Canonical Proposed WP ID | Resolution |
|---|---|---|---|---|---|
| `WP-MD-01` | Store Settings Integrity & Concurrency (`Merchant-Dashboard-Full-Audit-and-Recovery-Plan.md §15`) | `IMPLEMENTED` *(live E2E blocked)* | Workspace UX, Accessibility & Responsive Foundation | `WP-MD-09` | Historical `WP-MD-01` preserved; proposed UX/A11y foundation moved to `WP-MD-09` |
| `WP-MD-02` | Orders & Products Filter Parity and URL Synchronization (`WP-MD-02-Orders-Products-Filters.md`) | `PARTIALLY VERIFIED` *(SQL/Vitest/Build passed; E2E blocked)* | Orders Workbench Completeness (Sort, Saved Views, Safe Export/Bulk) | `WP-MD-10` | Historical `WP-MD-02` preserved; proposed Orders completeness moved to `WP-MD-10` |
| `WP-MD-03` | Inventory Movement History & Operational Audit (`WP-MD-03-Inventory-Movement-History.md`) | `PARTIALLY VERIFIED` *(SQL/Vitest/Build passed; E2E blocked)* | Persistent Notification Center & Outbox Delivery | `WP-MD-11` | Historical `WP-MD-03` preserved; proposed Notification Center moved to `WP-MD-11` |
| `WP-MD-04` | Customers Directory & Customer Management (`WP-MD-04-Customers-Directory.md`) | `PARTIALLY VERIFIED` *(SQL/Vitest/Build passed; E2E blocked)* | Operational Reports Center & Secure CSV Exports (Phase 1 & Phase 2) | `WP-MD-12` | Historical `WP-MD-04` preserved; proposed Reports Center moved to `WP-MD-12` (`Phase 1` / `Phase 2`) |
| `WP-MD-05` | Catalog Management Completeness — Categories, Brands & Delivery Zones (`WP-MD-05-Catalog-Management.md`, `WP-MD-05A/B/C`) | `PARTIALLY VERIFIED` *(SQL/Vitest/Build passed; E2E blocked)* | Catalog Productivity (Bulk, CSV Import/Export, Media Upload) | `WP-MD-13` | Historical `WP-MD-05` preserved; proposed Catalog Productivity moved to `WP-MD-13` |
| `WP-MD-06` | Order Management Completeness & Fulfillment Operations (`WP-MD-06-Order-Management-and-Fulfillment.md`) | `PARTIALLY VERIFIED` | *(No collision)* | — | Historical `WP-MD-06` preserved |
| `WP-MD-07` | Product Variants & Advanced Catalog (`WP-MD-07-Product-Variants-and-Advanced-Catalog.md`, `ADR-MD-07`) | `PARTIALLY VERIFIED` | *(No collision)* | — | Historical `WP-MD-07` preserved |
| `WP-MD-08` | Final E2E, TLS & Production Readiness Closure (`Merchant-Dashboard-Full-Audit-and-Recovery-Plan.md §13`) | `ACTIVE` / `BLOCKED` *(E2E & SQL TLS gates)* | Referenced in stale Working-Tree Note & `WP-MD-00` DoR | `WP-MD-00` (separate P0 CI gate; see §11.7) | `WP-MD-08` preserved as Production E2E/TLS closure; `WP-MD-00` & `WP-MD-08` separated in §11.7 |

### 11.6 Global Work Package Identity Registry & Classification (`WP-DS-03-FC`)

Classification convention: **Official WP** (independently scoped, owned, and acceptance-gated), **Child WP** (deliverable under an explicit parent WP), **Phase Node** (internal delivery phase; never counted as an official WP), **Task/Subtask** (execution-level activity), **Historical Reference** (retained for audit/traceability without current roadmap ownership).

| Namespace / Identifier(s) | Canonical Title / Scope | Classification | Lifecycle Status | Parent / Related Scope | Primary Source Path(s) |
|---|---|---|---|---|---|
| `WP-MD-00` | Baseline, CI & 9-Route E2E Release Gate | Official WP | `ACTIVE` (`P0`) | Gates Waves A–E | This Baseline (§11.1, §11.7) |
| `WP-MD-01` .. `WP-MD-07` | Historical MVP Merchant Dashboard WPs (Settings, Filters, Movements, Customers, Catalog, Orders, Variants) | Official WPs *(Historical)* | `IMPLEMENTED` / `PARTIALLY VERIFIED` | `WP-MD-08` (E2E/TLS closure) | `Merchant-Dashboard-Full-Audit-and-Recovery-Plan.md`, `WP-MD-02..07*.md` |
| `WP-MD-05A`, `WP-MD-05B`, `WP-MD-05C` | Categories (`05A`), Brands (`05B`), Delivery Zones (`05C`) | Child WPs | `PARTIALLY VERIFIED` | Parent: `WP-MD-05` | `WP-MD-05-Catalog-Management.md` |
| `WP-MD-08` | Final E2E, TLS & Production Readiness Closure | Official WP *(Historical/Active)* | `ACTIVE` / `BLOCKED` | Closes `WP-MD-01..07` E2E & SQL TLS | `Merchant-Dashboard-Full-Audit-and-Recovery-Plan.md §13` |
| `WP-MD-09` .. `WP-MD-13` | Proposed Merchant Dashboard WPs (UX/A11y, Orders Workbench, Notifications, Reports Center, Catalog Productivity) | Official WPs *(Proposed)* | `PROPOSED` (`P1`/`P2`) | Replaced colliding `WP-MD-01..05` | This Baseline (§11.1, §11.5), Feature Matrix |
| `WP-MD-12-P1`, `WP-MD-12-P2` | Reports Center Phase 1 (Operational) & Phase 2 (`RPT-005`) | Phase Nodes | `PROPOSED` | Inside `WP-MD-12` (not official WPs) | This Baseline (§11.2) |
| `WP-FIN-01`, `WP-OPS-01`, `WP-RET-01`, `WP-CUS-01`, `WP-MKT-01`, `WP-DEL-01`, `WP-DEL-02`, `WP-INV-01`, `WP-SEC-01`, `WP-SCALE-01` | Future Domain/Scale Official WPs (Finance, Activity, Returns, Customers, Marketing, Delivery, Inventory Counting, RBAC, Scale) | Official WPs *(Proposed)* | `PROPOSED` (`P1`–`P3`) | Wave C–E (`DEC-008..021`) | This Baseline (§11.1), Feature Matrix |
| `WP-INV-02` | Dedicated Stock-Level Inventory Workspace (`INV-009`) | Official WP *(Conditional)* | `DEFERRED` | `DEC-020` (excluded from P0–P3 totals) | This Baseline (§11.4), `DEC-020` |
| `WP-OV-01` .. `WP-OV-08` | Merchant Overview Implementation Sub-Waves | Tasks / Subtasks *(Historical)* | `PARTIALLY VERIFIED` | Historical Overview build (`58658d7`) | `Merchant-Dashboard-Overview-Implementation.md` |
| `WP-OV-09`, `WP-OV-10`, `WP-OV-10.10`, `WP-OV-11` | Overview Independent Verification, Remediation & Audit Passes | Historical References | `COMPLETED` / `BLOCKED` *(TLS/E2E)* | Audited `WP-OV-01..08` | `Merchant-Dashboard-Overview-Independent-Verification.md`, `Merchant-Dashboard-Full-Audit-and-Recovery-Plan.md` |
| `WP-00..11` (incl. `05M`, `06A/B`), `WP-A/B/C`, `WP-FE-*`, `WP-HOST-01`, `WP-QA-01`, `WP-SEC-*`, `WP-CSP-01`, `WP-CODEQL-IMG-01`, `WP-LOGO-01` | Repository-Wide Platform, Security, Hosting, QA & Frontend Foundation WPs | Historical / Parallel References | Various *(outside MD roadmap)* | Out of Merchant Dashboard scope | `doc/02-architecture/`, `doc/05-data/`, `doc/06-security/`, `doc/07-quality/`, `doc/10-open-items/` |

### 11.7 `WP-MD-00` vs `WP-MD-08` Scope & Acceptance Boundary

- **`WP-MD-00` (Baseline, CI & 9-Route E2E Release Gate — P0):** Owns baseline alignment at `134f815`, green frontend/backend CI build & unit/Vitest/non-TLS integration gates, and 9-route Playwright spec inventory readiness before Waves A–E (`WP-MD-09..13`) proceed. **Excludes** resolving external Production-host SQL Server 2022 TLS (`InventoryAdjustmentTests.Test4`) or full live multi-environment production sign-off.
- **`WP-MD-08` (Final E2E, TLS & Production Readiness Closure — Active/Blocked):** Owns resolving the SQL Server 2022 `InventoryAdjustmentTests.Test4` TLS certificate blocker and executing full authenticated 6-viewport RTL/LTR Playwright E2E closure across implemented `WP-MD-01..07` surfaces.
- **Relationship:** Independent gates in a sequential release strategy. Passing `WP-MD-00` CI/baseline gates does **not** close `WP-MD-08`'s SQL TLS / live E2E blockers, and `WP-MD-08` blocks production release sign-off rather than blocking `WP-MD-09..13` DoR preparation.

### 11.8 Git Provenance Summary (`WP-DS-03-FC`)

- Historical `WP-MD-02..07` and Overview/Audit records in `doc/01-product/merchant-dashboard-discovery/` record `feature/wp-qa-01g-and-storefront-updates` @ `7bc42b3a96a8f4eaaf09a30e72cbd179cb35a20d` as their starting context.
- Verified via Git: `7bc42b3` is an ancestor of `134f815` (`git merge-base --is-ancestor 7bc42b3 134f815` = exit `0`), and all 16 historical discovery files were committed onto `feature/merchant-dashboard-completeness` in commit `58658d7` (`feat(merchant): complete Merchant Dashboard...`).

---

## 12. Cross-Reference & Integrity Validation (`WP-DS-03-FC`)

| Validation Check | Result | Details |
|---|---|---|
| **Unique Feature IDs** | **132** | `SHL-001..012` (12), `OVR-001..014` (14), `ORD-001..019` (19), `CAT-001..014` (14), `INV-001..009` (9), `CUS-001..008` (8), `FUL-001..009` (9), `FIN-001..007` (7), `RET-001..005` (5), `RPT-001..008` (8), `MKT-001..004` (4), `NOT-001..004` (4), `AUD-001..003` (3), `SET-001..008` (8), `SEC-001..008` (8) |
| **Duplicate Feature IDs** | **0** | Verified across all 15 domain tables |
| **Undefined Feature References** | **0** | Removed/corrected invalid `SHELL-010`, `SHELL-012`, `FIN-010` references across all three canonical documents |
| **Orphaned Features** | **0** | Every Feature ID maps to a domain in §2, a target WP (or deferred/future WP) in §11, and applicable decisions in `Merchant-Dashboard-Owner-Decisions.md` |
| **WP ID Collisions / Circular Edges** | **0** | Colliding `WP-MD-01..05` proposals reassigned to `WP-MD-09..13` (§11.5); global census & `WP-MD-00` vs `WP-MD-08` boundary documented (§11.6–§11.8); acyclic DAG in §11.1 |

---

## Appendix A — Research References (Accessed 16 December 2026)

Comparative UX/IA and standards references (used as pattern/standard references only; never as RetailFlow business rules):
- **Shopify Admin:** [Shopify Admin Overview](https://help.shopify.com/en/manual/shopify-admin/shopify-admin-overview), [Managing Orders & Statuses](https://help.shopify.com/en/manual/fulfillment/managing-orders/order-status), [Inventory States](https://help.shopify.com/en/manual/inventory-and-locations/fundamentals/inventory-states), [User Roles & Permissions](https://help.shopify.com/en/manual/your-account/users/roles).
- **WooCommerce Analytics:** [Analytics & Sales Reports](https://woocommerce.com/document/woocommerce-analytics/) (metric definitions, date basis, data freshness).
- **BigCommerce:** [Designing the UI / BigDesign](https://docs.bigcommerce.com/developer/docs/integrations/apps/guide/ui) (consistent design system & component contracts).
- **W3C Accessibility:** [WCAG 2.2 Recommendation](https://www.w3.org/TR/WCAG22/) (Keyboard, Focus Not Obscured, Contrast Minimum 4.5:1, Target Size 24×24, Reflow 320px, Labels/Instructions).
- **OWASP:** [OWASP ASVS 5.0](https://owasp.org/www-project-application-security-verification-standard/) and [OWASP CSV Injection](https://owasp.org/www-community/attacks/CSV_Injection) (applicable to future `WP-MD-02`/`04`/`05` exports).
