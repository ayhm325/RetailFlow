# RetailFlow — Merchant Dashboard Master Implementation Plan

**Document type:** Product & Engineering Master Plan  
**Prepared:** 16 December 2026  
**Repository:** `ayhm325/RetailFlow`  
**Target branch:** `feature/merchant-dashboard-completeness`  
**Baseline HEAD:** `30fe743216fe9681b30df54c615c3a74dccdbc7b`  
**Governing methodology:** `RetailFlow_Engineering_Methodology_v1.5.md` (6 December 2026)  
**Status:** Historical planning baseline (16 Dec 2026). All core sections (`overview`, `orders`, `products`, `categories`, `brands`, `inventory-movements`, `stock-counts`, `customers`, `zones`, `reports`, `finance`, `returns`, `settings`, `owners`, `notifications`) are now implemented in `web/src/features/merchant/`. For live design tokens and shell rules, see [`web/DESIGN.md`](./web/DESIGN.md) and [`doc/02-architecture/Frontend-Design-System.md`](./doc/02-architecture/Frontend-Design-System.md).

---

## 1. Executive Decision

RetailFlow does **not** need a replacement Merchant Dashboard or a wholesale rewrite. The current product already has substantial working foundations: overview analytics, order lifecycle and failed-delivery recovery, customer directory/profile and order history, product variants, inventory movement ledger, category hierarchy, brand management, delivery zones, settings, and store-scoped security controls.

The program is therefore a **completeness and operational maturity program**:

1. Stabilize the repository baseline and prove the current CI state.
2. Improve daily merchant workflows without duplicating existing capabilities.
3. Add missing operational systems that have clear business value.
4. Introduce financial and return workflows with correct accounting semantics.
5. Add growth and scale capabilities only after their business rules and dependencies are justified.

The product must remain a COD-first commerce platform until a payment provider and its operating model are explicitly selected. COD collection, financial reconciliation, refunds, and payment settlement are different concepts and must not be represented as one `PaymentStatus` flag.

## 2. Repository Baseline and Evidence Confidence

### 2.1 Baseline

- The target branch currently resolves to commit `30fe743216fe9681b30df54c615c3a74dccdbc7b`.
- The commit includes follow-up fixes touching catalog variant price sorting, migration/integration test assumptions, merchant settings concurrency preconditions, and accessibility/UI-related behavior.
- GitHub Actions run `49736863044` for this SHA was still `in_progress` at the latest check. Frontend Quality Gates, the main Build/Integration job, Redis Integration and SQL Integration Shard 2 completed successfully. SQL Integration Shards 1 and 3 failed; Frontend Browser E2E/Axe was still running.
- Current failed tests observed in the run logs (reproduce before deciding whether each is an application, contract or test defect):
  - **Shard 1:** `WP02IdentityClaimsAndRoleStoreTests.Corrective_TestC_LegitimateDualRole_CustomerAndMerchantOwner_CanAccessMerchantEndpoint_WithMerchantLifetime` expected `NoContent`, received `OK` (test lines 772–783).
  - **Shard 1:** `FailedDeliveryPersistenceAndMigrationTests.ValidLegacyDataset_MigrationSucceeds_BackfillsAllStates_AndDownRollsBackCleanly` failed with SQL `Invalid column name 'ReservationStatus'`.
  - **Shard 3:** `MerchantProductVariantsSqlIntegrationTests.Variants_EndToEnd_Catalog_Storefront_Cart_ConcurrentCheckout_Orders_Ledger_And_TenantIsolation_On_SqlServer` expected `Conflict`, received `BadRequest` at test line 227.
- Shard 1 logs also show `EmailOutboxBackgroundService` attempting to access a test database after that database became unavailable. Investigate whether this is fixture/background-service lifetime leakage or an unrelated teardown artifact; do not dismiss it without reproduction.
- The earlier CI failures on older commits must **not** be automatically carried forward as current defects. Reproduce the latest failures on the exact HEAD and distinguish application behavior, test expectation, migration fixture and test-host lifecycle.

### 2.2 Existing capabilities to preserve — do not re-implement

| Area | Existing foundation to preserve |
|---|---|
| Overview | Period-aware sales KPIs, comparison mode, chart/data-table view, action center, order pipeline, stock snapshot, recent movements, top products and recent orders. |
| Orders | Server-side search and filters including payment/disposition/date ranges, paging, order state transitions, failed-delivery recovery, COD collection, history timeline, packing slip, optimistic concurrency. |
| Customers | Store-scoped registered customer directory, search, activity/order filters, profile, paginated order history. No guest-customer model is implied. |
| Products | Product lifecycle, search and filtering, product variants/options, variant-level stock, inventory edits, media URL management, archive. |
| Inventory | Physical stock movement ledger and latest movement summary; reservation-only changes remain conceptually separate from physical stock changes. |
| Catalog structure | Category hierarchy, brand management, usage counts and safe-delete behavior. |
| Delivery | Delivery zones with flat fees, enabled state, usage/order counts and safe-delete behavior. |
| Settings | Authenticated settings retrieval, store/settings versions, inventory low-stock threshold, store addresses, branding and fulfillment settings. |
| Security | Merchant authorization, store resolution and tenant-claim matching, same-origin CSRF protection, no-store controls and concurrency checks on applicable mutations. |

### 2.3 Known gaps to validate before implementation

Some existing discovery documents are dated 15 December and refer to an earlier branch/commit. They are useful investigation records, **not proof of the latest implementation state**. At the start of each work package, inspect the current code, tests, API contracts, database model and latest commit. Mark every finding as:

- `CONFIRMED`: reproduced in current HEAD.
- `ALREADY IMPLEMENTED`: exists and is verified in current HEAD.
- `PARTIALLY IMPLEMENTED`: some layers or behaviors are missing.
- `NOT FOUND`: searched relevant application, API, persistence, tests and UI paths without finding support.
- `UNVERIFIED`: insufficient runtime or test evidence.

Do not convert an old audit observation directly into a code task without this revalidation.

## 3. Product Principles and Non-Negotiable Constraints

1. **Preserve current business behavior:** Do not regress catalog/storefront routes, DTOs, customer authentication, MFA, sessions, CSRF, cart, checkout, reservation, inventory, order states, tenant context or established merchant workflows.
2. **No UI-only features:** A feature is not complete until its required Domain rules, Application contracts, API, persistence, authorization, observability, tests and UI are delivered.
3. **Backend authorization is authoritative:** Hiding buttons in React is not access control.
4. **Store isolation is mandatory:** Every merchant query, mutation, export, notification, file reference, background job and report must be bound to the resolved `StoreId` and authorized actor.
5. **Concurrency is explicit:** State-changing operations must define their concurrency mechanism (`If-Match`/row version, atomic conditional update, transaction, or another justified mechanism).
6. **Duplicate submissions are safe:** Mutations with financial, stock, order or bulk effects must define idempotency and duplicate-click/retry behavior.
7. **Money semantics are explicit:** Product sales, order total, delivery fee, COD due, COD collected, refunds, cash reconciliation and provider settlement must never be conflated.
8. **Time semantics are explicit:** Persist UTC timestamps; calculate merchant-facing business dates using the store's configured time zone; use half-open date ranges where applicable.
9. **Evidence before completion:** Every package is linked to a commit and includes reproducible test/build/browser evidence. A green TypeScript build alone is not proof of end-to-end correctness.
10. **Incremental delivery:** One bounded Work Package per implementation cycle, with explicit dependencies and no unrelated redesign.

## 4. Target Merchant Workspace Information Architecture

This is a functional grouping, not a requirement to add every item as a permanent sidebar entry. Use nested navigation, tabs or contextual links where appropriate.

| Workspace group | Target capabilities |
|---|---|
| Workspace | Overview / operational command center |
| Sales | Orders, returns and exchange workflow |
| Catalog | Products, categories and brands |
| Inventory | Inventory snapshot, movement history and stock counts |
| Customers | Customer directory, profiles, notes, tags and segments |
| Fulfillment | Delivery zones, delivery rules and operational exceptions |
| Finance | COD collection ledger, cash reconciliation and refund records |
| Marketing | Discount codes and promotions |
| Analytics | Reports, saved report filters and exports |
| Communication | Notifications and notification preferences |
| Administration | Store settings, staff permissions and activity history |

**Navigation rule:** Do not expose unfinished routes or dead menu items. Keep the current navigation concise; add an item only when its workflow is usable end to end.

## 5. Prioritized Roadmap

| Order | Work Package | Priority | Tier | Main outcome | Dependencies |
|---:|---|---|---|---|---|
| 0 | `WP-MD-00` Baseline, CI and release-quality gate | P0 | Tier 3 | Current HEAD has trustworthy build, SQL, security and browser evidence | None |
| 1 | `WP-MD-01` Workspace UX, accessibility and responsive foundation | P1 | Tier 2/3 by finding | Consistent, keyboard-usable, accessible and responsive admin experience | WP-MD-00 baseline |
| 2 | `WP-MD-02` Orders Workbench completeness | P1 | Tier 2/3 | Fast, safe daily order operations, saved views and controlled bulk workflows | WP-MD-00, WP-MD-01 |
| 3 | `WP-MD-03` Persistent notification center and operational event delivery | P1 | Tier 3 | Actionable alerts with reliable delivery and per-store isolation | Event/outbox design; WP-MD-00 |
| 4 | `WP-MD-04` Reports center and secure exports | P1 | Tier 2/3 | Trustworthy reports and reusable data exports | WP-MD-00; finance reports depend on WP-FIN-01 |
| 5 | `WP-MD-05` Catalog productivity: bulk actions, CSV and media upload | P1 | Tier 2/3 | Manage catalog at scale without unsafe manual repetition | WP-MD-00, storage decision for uploads |
| 6 | `WP-FIN-01` COD collection ledger and reconciliation | P1 | Tier 3 | Accurate cash collection and day-end reconciliation | WP-MD-00; domain/accounting design |
| 7 | `WP-OPS-01` Persistent merchant activity history | P1 | Tier 3 | Auditable user-visible history of sensitive merchant actions | WP-MD-00; event/audit design |
| 8 | `WP-RET-01` Returns and refund records | P2 | Tier 3 | Controlled return, inspection, restock and refund lifecycle | WP-FIN-01; inventory ledger integration |
| 9 | `WP-CUS-01` Customer management lite | P2 | Tier 2/3 | Customer notes, tags, segments and safe exports | WP-MD-00; privacy review |
| 10 | `WP-MKT-01` Discounts and promotions | P2 | Tier 3 | Checkout-safe promotional pricing | WP-MD-00; checkout pricing decision |
| 11 | `WP-DEL-01` Advanced delivery rules | P2 | Tier 3 | More accurate coverage, fee and ETA rules | WP-MD-00; checkout compatibility |
| 12 | `WP-INV-01` Stock counting and reconciliation | P2 | Tier 3 | Physical count sessions and controlled adjustments | Inventory ledger; WP-MD-00 |
| 13 | `WP-SEC-01` Merchant staff and permissions (RBAC) | P2 | Tier 3 | Multiple authorized staff with least privilege | Identity/session/security architecture review |
| 14 | `WP-SCALE-01` Suppliers, purchase orders and multi-location inventory | P3 | Tier 3 | Multi-location and procurement capabilities | WP-INV-01; explicit business validation |
| 15 | `WP-DEL-02` Carrier/driver integrations | P3 | Tier 3 | External delivery lifecycle and tracking integrations | WP-DEL-01; provider selection |

P0 and P1 are the first completion program. P2/P3 are planned capabilities, not permission to implement all of them immediately.

---

# 6. Work Package Specifications

## WP-MD-00 — Baseline, CI and Release-Quality Gate

**Priority:** P0 · **Tier:** 3 · **Purpose:** Establish whether the target branch is a safe baseline before adding capabilities.

### Scope

- Confirm branch and HEAD SHA in the actual local workspace before work starts.
- Inspect `git status`, staged/unstaged/untracked files and existing local changes. Never overwrite or discard developer work.
- Complete current GitHub Actions run `49736863044` for SHA `30fe743216fe9681b30df54c615c3a74dccdbc7b`; record each job, failed test, trace and artifact.
- Re-run only failed or unverified tests first, then run the complete required CI matrix.
- Reconcile old discovery documentation with the current source and update stale branch/SHA/status references.
- Verify migrations against a clean SQL Server database and supported legacy upgrade fixtures.
- Review the latest Axe-Core and Playwright failures, including Arabic RTL, English LTR, tablet and mobile.

### Acceptance criteria

- Exact baseline branch/SHA is recorded.
- No unreviewed local changes are overwritten.
- Required build, unit, SQL integration, Redis integration, frontend quality, E2E and accessibility gates pass, or each remaining blocker has a reproduced defect, owner and explicit release-blocking status.
- SQL migration tests prove upgrade behavior on clean and supported legacy schemas; rollback behavior is tested where rollback is permitted by data-safety rules.
- No test is deleted, skipped, weakened or conditionally bypassed just to obtain green CI.
- A current-state evidence report distinguishes application defect, test defect, test-environment defect and flaky test.

### Required evidence

Workflow URL and job IDs, full test names and failure output, commit SHA, migration logs, Playwright report/traces, axe violations, and final `git diff --check`.

### Stop conditions

Any unexplained 500, tenant-isolation regression, failed checkout/inventory concurrency test, migration data loss, or serious accessibility failure blocks dependent feature implementation.

## WP-MD-01 — Workspace UX, Accessibility and Responsive Foundation

**Priority:** P1 · **Tier:** 2 unless an auth/security defect is found, then Tier 3.

### Scope

- Audit all current merchant sections and their shared shell, navigation, headers, filters, dialogs, tables/cards, banners, loading/error/empty states.
- Standardize semantic design tokens, spacing, typography, control sizes, status semantics, focus rings and interactive states. Preserve the established visual identity unless the audit proves a specific usability issue.
- Remove ad hoc hardcoded colors where they conflict with semantic tokens.
- Test Arabic RTL and English LTR, keyboard-only use, visible focus, screen-reader naming, dialog focus management, form labels and accessible chart alternatives.
- Verify responsive layouts at narrow mobile, common mobile, tablet, laptop and desktop viewports. Pay special attention to 768–1023px layouts where tables and the desktop sidebar compete for width.
- Standardize native/Radix controls so dark-theme behavior is predictable across supported browsers.
- Define shared patterns for filter bars, table/card switching, pagination, bulk selection, confirmations and operation notices.

### Acceptance criteria

- All existing sections remain reachable through valid routes; invalid section names do not silently masquerade as Overview.
- No horizontal page overflow at supported viewports, except an explicitly designed and usable table scroll region.
- All primary workflows work with keyboard only.
- No unresolved WCAG 2.2 A/AA failures in the merchant journey; any accepted exception is documented with rationale and a remediation owner.
- Arabic and English content is correctly localized; no direction-dependent control is broken.
- Touch targets and focus visibility meet the chosen WCAG 2.2 AA implementation target; do not mistake AAA-only criteria for AA requirements.
- Screenshots and Playwright tests cover every section in RTL/LTR and representative viewports.

### Out of scope

A complete visual rebrand, new theme direction, or component-library replacement.

## WP-MD-02 — Orders Workbench Completeness

**Priority:** P1 · **Tier:** 2 for query/UI work; Tier 3 for bulk state-changing operations.

### Existing foundation

Order list, filters, server-side pagination/search, date range, payment/disposition filters, state transitions, delivery recovery, COD collection, timeline and packing slip already exist in the baseline audit. Revalidate before adding anything.

### Scope

1. Add deterministic server-side sorting with stable tie-breakers for date, order number and total.
2. Add saved views for common queues (new/pending confirmation, preparing, delayed, failed delivery, awaiting COD, pending inventory disposition). Persist view definitions store-scoped and version them.
3. Improve search only where missing: customer display name, order number, phone and product/SKU search. Avoid exposing PII in query strings or logs; follow the existing POST search pattern where appropriate.
4. Add bulk selection and a bulk action preview. Begin with low-risk actions such as export and print. Add status-changing bulk actions only after per-order eligibility and partial-success semantics are designed.
5. For every bulk mutation, validate each order's current state and version independently; return a per-order outcome (success, conflict, invalid transition, not found) rather than falsely reporting all-or-nothing success.
6. Add safe list export, with explicit indication of selected rows versus all rows matching filters.
7. Keep filters, sorting, page and saved view reflected in navigation state where safe; preserve PII exclusions.

### Acceptance criteria

- Saved views are store-scoped, survive reload, and cannot reference another store's data.
- Sorting is stable across pagination and uses server-side semantics.
- A user cannot confirm, reject, collect, cancel, or advance an order through an invalid state or stale version.
- Double-clicks, network retries and duplicate requests do not duplicate business effects.
- Bulk operations show a preflight summary, require confirmation for consequential mutations, and report per-order outcomes.
- CSV exports match the selected view and filter set and include a generated-at timestamp and store timezone context.
- Customer phone/email data is never leaked through URL query strings or unauthorized exports.

### Safety rule

Do not add a generic "apply any action to all selected orders" mechanism. Expose only actions with explicit state eligibility and safe retry semantics.

## WP-MD-03 — Persistent Notification Center and Operational Event Delivery

**Priority:** P1 · **Tier:** 3.

### Scope

- Convert high-value operational events into durable, store-scoped notifications: new pending order, overdue confirmation, delayed preparation/dispatch, failed delivery, pending return disposition, COD awaiting collection, low/out-of-stock, and store configuration blockers.
- Define notification event identity, severity, occurrence time, entity reference, action route, deduplication key, expiration/archive policy and read/seen state.
- Persist events through a reliable outbox or equivalent transactionally safe mechanism when the event must not be lost between database commit and dispatch.
- Add in-app notification center, unread count, mark-read and notification preferences.
- Use SignalR or a justified polling fallback for updates. Real-time delivery is an optimization; durable persistence and replay on reconnect are mandatory.
- Authorize hub connections and groups using authenticated store membership; never trust a client-supplied store identifier.

### Acceptance criteria

- A committed business event creates at most one logical notification per configured deduplication rule.
- A rolled-back business transaction does not emit a false success notification.
- Reconnect/retry does not lose unread notifications or create uncontrolled duplicates.
- Cross-store access is rejected at API and real-time transport layers.
- Notification payloads contain only the minimum necessary personal data.
- Notifications link to the exact filtered queue or entity that needs action.
- User preferences can disable non-critical channels without hiding critical in-app operational events.

### Technical direction

Use the existing order/inventory domain events where suitable. Do not broadcast directly from a controller before transaction completion. A transactional outbox is preferred where database commit and notification dispatch must be coordinated. Apply SignalR only after authorization and event ownership are proven.

## WP-MD-04 — Reports Center and Secure Exports

**Priority:** P1 · **Tier:** 2/3 depending on report sensitivity and persistence.

### Initial report set

- Sales by period (with explicit product-sales definition).
- Orders by commercial, fulfillment and payment state.
- Top products and variants by units and value.
- Inventory availability, low stock and out of stock.
- Inventory movements by product, operation, date and actor.
- Customers by registration and order activity.
- COD collection and reconciliation (only after WP-FIN-01).
- Returns/refunds (only after WP-RET-01).

### Scope

- Define one canonical metric dictionary: calculation, included/excluded statuses, date attribution, currency, timezone and rounding.
- Provide date presets and custom date ranges, server-side filters and explicit empty states.
- Provide CSV download for small exports and background export jobs for large datasets.
- Include status/expiry for background exports and a controlled download route.
- Apply export permissions, store isolation, PII minimization and audit events.
- Protect CSV consumers from formula injection; use a correct CSV library/escaping strategy, not naive string concatenation.

### Acceptance criteria

- Every report metric reconciles with its defined source query and Overview metric where definitions are intentionally shared.
- Reports clearly distinguish gross product sales, order totals, delivery fees, COD due, COD collected, refunds and net amounts.
- Date ranges use store timezone correctly and have documented inclusive/exclusive boundaries.
- Exported records match current filters and do not include hidden columns or data the actor cannot access.
- Large exports do not hold HTTP requests open indefinitely; jobs are bounded, retry-safe and expire securely.
- Export requests and downloads are auditable.

## WP-MD-05 — Catalog Productivity: Bulk Operations, CSV and Media Upload

**Priority:** P1 · **Tier:** 2 for UI; Tier 3 for stock mutations, storage and variant identity handling.

### Scope

**A. Bulk catalog operations**
- Select products and apply a bounded set of safe operations: publish, move to draft, archive and approved field updates.
- Provide eligibility preview and per-product outcomes.
- Respect row versions and report conflicts without silently overwriting concurrent edits.

**B. CSV product import/export**
- Publish a versioned, downloadable CSV template and field mapping guide.
- Validate headers, encoding, numeric/currency precision, category/brand references, status, SKU uniqueness, variant definitions and media references.
- Provide dry-run preview and row-level errors before applying changes.
- Use stable product/variant identifiers or deterministic SKU matching; never assume variant IDs remain stable if option combinations are rewritten.
- Make stock imports write inventory ledger entries with actor, reason and source job.
- Support import idempotency and safe resume for large jobs.

**C. Media uploads**
- Replace URL-only workflow with controlled file upload while preserving existing URL support where allowed.
- Introduce storage abstraction and provider-neutral file references.
- Validate file size, extension, MIME signature, image decode, dimensions and allowed formats; randomize object names; prevent path traversal and unsafe remote fetches.
- Define image ordering, alt text, replacement and deletion behavior.

### Acceptance criteria

- Invalid CSV files are rejected before mutation; preview describes the exact intended changes.
- A failed row cannot silently corrupt unrelated rows.
- Re-running the same import job does not duplicate products or ledger events.
- Stock changes are reflected in the inventory ledger and cannot violate `OnHand >= Reserved`.
- Variant SKU/combination identity remains consistent with cart, order snapshots and historical inventory movements.
- Uploaded files are scoped to the store, cannot be used to overwrite another tenant's asset, and pass file validation.
- Product list, Storefront, cart and checkout integration tests pass after bulk operations/import.

## WP-FIN-01 — COD Collection Ledger and Cash Reconciliation

**Priority:** P1 · **Tier:** 3.

### Business distinction

Current order `PaymentStatus` values (`Pending`, `Collected`, `Voided`) express a simplified COD status. They do not constitute a complete financial ledger, cash drawer, reconciliation or payout system.

### Scope

- Model a durable collection record linked to order, store, actor, amount, currency, collection time, collection method and idempotency key.
- Preserve the current order lifecycle contract unless an explicit domain decision changes it. Collection must remain atomic with the current required inventory/order effects.
- Support partial/incorrect collection only if the business policy explicitly requires it; otherwise reject amount mismatches with a clear reason.
- Introduce cash session/day-close reconciliation: expected COD, recorded collections, actual cash/bank amount and discrepancy reason.
- Record adjustments as immutable corrective entries, not destructive edits to historical collections.
- Distinguish `Order.Total`, amount due, amount collected, cash physically received, and any later bank deposit/settlement.

### Acceptance criteria

- One logical COD collection can be recorded only once under retries/concurrent requests.
- Collection event and associated order/inventory changes commit atomically or have a proven recovery strategy.
- Every collection is traceable to order, actor, amount, currency and timestamp.
- Reconciliation can explain every expected-versus-actual difference.
- Closed cash sessions are immutable except through audited adjustment entries.
- Reports never imply bank settlement from a merchant marking cash as collected.
- Currency minor-unit precision is enforced using the store/order currency.

### Out of scope

Card payment processing, payment-provider payouts and automated bank settlement until a provider and contract are selected.

## WP-OPS-01 — Persistent Merchant Activity History

**Priority:** P1 · **Tier:** 3.

### Scope

- Inventory current `RetailFlow.Audit.*` logging, configured sinks and retention before designing a UI. Structured application logs are not automatically a durable merchant activity ledger.
- Define auditable business actions: order state changes, COD collection, refund/return handling, stock adjustments, product publish/archive, pricing/discount changes, store settings and staff permission changes.
- Store actor, store, event type, entity reference, timestamp, correlation/trace ID and a sanitized summary.
- Store sensitive before/after values only when necessary and permitted; never store credentials, tokens, MFA secrets or raw payment secrets.
- Provide merchant-facing filterable activity history with role-based visibility.

### Acceptance criteria

- Critical actions produce exactly one durable audit record or have a documented deduplication model.
- Audit records are immutable to ordinary merchant users.
- Cross-store query tests prove strict tenant isolation.
- Personal and security-sensitive data are redacted/minimized.
- Activity viewer supports filters by actor, entity, event and date without exposing raw internal identifiers unnecessarily.

## WP-RET-01 — Returns, Exchanges and Refund Records

**Priority:** P2 · **Tier:** 3.

### Scope

- Design a return aggregate separate from failed-delivery recovery and the current failed/cancelled inventory disposition workflow.
- Support return request, approval/rejection, item quantities, receipt/inspection, accepted/rejected quantities, reason codes and final disposition.
- Support partial and full returns. Preserve historical order item SKU, variant, unit price and currency snapshots.
- Restock through the inventory adjustment ledger only after the item is physically received and approved as restockable.
- Record damaged/lost/non-restockable outcomes separately.
- Create refund records independent from the physical return. For COD, represent a merchant-issued/manual refund and its evidence/status; do not claim an external transfer occurred merely because a record was created.
- Add a payment-provider adapter only when online payments are actually introduced.

### Acceptance criteria

- Return eligibility and time limits are explicit domain rules.
- Quantities returned cannot exceed quantities ordered minus already returned quantities.
- Repeated actions are idempotent and concurrency-safe.
- Inventory changes only on the correct physical/approved transition.
- Refund totals cannot exceed the eligible paid/collected amount under the chosen business policy.
- Original order, return, refund and inventory movements remain independently auditable.
- Customer and merchant views show consistent lifecycle state.

## WP-CUS-01 — Customer Management Lite

**Priority:** P2 · **Tier:** 2/3.

### Scope

- Extend the existing registered customer directory rather than creating a duplicate customer identity model.
- Add store-scoped customer tags and internal notes with actor/time history.
- Add useful segments based on explainable filters: repeat customers, first-time customers, inactive/no recent orders and high confirmed order value.
- Clearly distinguish registered customers from guest shoppers if guest checkout is introduced later; guest customer support is not part of this package.
- Add secure CSV export with explicit PII fields/permissions.

### Acceptance criteria

- Customer identity remains store-scoped and is never merged using phone/name heuristics.
- Notes are private to merchant staff and never appear in the public storefront/customer APIs.
- Segment definitions are reproducible and explain their matching rules.
- Search PII does not leak into URL or logs.
- Export respects permissions, minimizes data and is auditable.

## WP-MKT-01 — Discounts and Promotions

**Priority:** P2 · **Tier:** 3.

### Recommended first release

Start with one discount per order and simple explicit rules. Do not introduce combinable or stacked discounts until the pricing engine and business cases justify the additional complexity.

### Scope

- Percentage and fixed-amount discounts.
- Discount code eligibility and validity windows based on store timezone.
- Minimum subtotal, eligible products/categories/brands and total/per-customer use limits.
- Optional free-delivery promotion only after delivery-fee interaction is designed.
- Atomic redemption counting to prevent concurrent overuse.
- Persist discount code/rule snapshot, eligible items, amount and currency on the order.
- Display discount breakdown on cart, checkout, customer confirmation, merchant order detail and reports.

### Acceptance criteria

- The server, not the browser, calculates eligibility and discount amounts.
- Invalid, expired, exhausted or ineligible codes fail with clear validation.
- Concurrent redemptions cannot exceed use limits.
- Price precision, rounding and refund interactions are deterministic.
- Existing order snapshots remain unchanged when a discount is later edited or deactivated.
- Checkout total and merchant order detail reconcile exactly.

## WP-DEL-01 — Advanced Delivery Rules

**Priority:** P2 · **Tier:** 3.

### Scope

- Expand the current name + flat-fee zone model only after defining supported service geography: city, district/neighborhood and/or postal code.
- Add optional minimum order amount, free-delivery threshold and estimated delivery window.
- Define deterministic rule precedence when areas overlap.
- Define disabled-zone and historical-order behavior; preserve order snapshots of applied zone name/fee.
- Keep geographic polygons/GIS out of initial scope unless actual service coverage requires them.

### Acceptance criteria

- Every valid delivery address maps to zero or one unambiguous active delivery rule.
- Overlapping/ambiguous rules are rejected or have documented precedence.
- Checkout recalculates and validates the fee server-side.
- Historical orders retain original delivery fee and zone snapshot after rule changes.
- Store timezone and currency precision are respected.
- Address/zone validation has integration tests for positive, negative, boundary and cross-store cases.

## WP-INV-01 — Stock Counting and Reconciliation

**Priority:** P2 · **Tier:** 3.

### Scope

- Introduce stock count sessions with open, in-progress, submitted, reviewed and closed states.
- Capture system quantity snapshot, counted quantity, variance, counter, reviewer and reason.
- Define treatment of reservations and orders occurring while a count is open; do not apply stale counted values blindly.
- Apply approved differences through the inventory ledger using dedicated operation/reason codes.
- Add count worksheet/export and variance report.

### Acceptance criteria

- A count cannot reduce on-hand below reserved stock.
- Concurrent checkout/stock changes are detected and reconciled rather than overwritten.
- A count adjustment creates an auditable ledger event.
- Duplicate submission/approval cannot apply variance twice.
- Closed sessions cannot be edited without a new corrective session.

## WP-SEC-01 — Merchant Staff and Permissions (RBAC)

**Priority:** P2 · **Tier:** 3.

### Scope

- Define the owner/staff relationship and per-store membership model before introducing roles.
- Candidate roles: Owner, Manager, Orders/Fulfillment operator, Inventory operator and Read-only. Prefer explicit permission capabilities over role-name checks scattered through code.
- Add invitations, expiry, acceptance, revocation, session invalidation/permission refresh and MFA policy.
- Replace assumptions that every merchant action is `MerchantOwner` only after a reviewed authorization migration plan.
- Enforce permissions in API policies/handlers and verify object/store ownership; UI visibility is secondary.

### Acceptance criteria

- Every merchant endpoint has a documented permission requirement.
- Tests cover allowed, denied, revoked, expired and cross-store access.
- Permission changes take effect within a documented session/refresh window.
- Staff cannot elevate themselves or invite staff beyond their authority.
- Sensitive operations (finance, settings, staff/security) require elevated permission and, where justified, MFA re-verification.
- Existing MerchantOwner accounts retain intended access through migration/backward compatibility.

## WP-SCALE-01 — Suppliers, Purchase Orders and Multi-Location Inventory

**Priority:** P3 · **Tier:** 3 · **Requires a separate architecture decision.**

### Scope candidates

- Supplier directory and supplier product/SKU references.
- Purchase orders and receiving workflow.
- Multiple stock locations/warehouses with transfers and location-specific available/reserved inventory.
- Reconcile cart reservations, checkout, fulfillment, movement ledger and reporting by location.

### Gate before approval

Do not start this package until actual merchant workflows require multiple locations or supplier procurement. It changes foundational inventory identity and must be evaluated across cart, reservation, checkout, order snapshots and stock ledger, not treated as a simple new dropdown.

## WP-DEL-02 — Carrier and Driver Integrations

**Priority:** P3 · **Tier:** 3.

### Scope candidates

- Carrier/driver assignment, tracking reference, label or manifest creation, delivery status callbacks and retry/reconciliation.
- Provider adapter boundary, credentials isolation, webhook signature validation, replay protection and idempotent event processing.
- Preserve the existing internal fulfillment state machine as the system of record; map provider states explicitly rather than accepting arbitrary external values.

### Gate before approval

Select an actual provider and confirm supported Jordanian service areas, pricing, API access, tracking events and operational ownership first.

---

## 7. Cross-Cutting Engineering Requirements

### 7.1 API and Domain

- Keep API contracts typed and version-aware.
- Separate query/read models from state-changing commands.
- Validate business invariants in Domain/Application layers, not React.
- Use Problem Details/consistent error codes and useful validation paths.
- Bound pagination, export ranges, upload size and bulk batch size.

### 7.2 Data and Transactions

- Every schema change has an EF migration and a data migration/rollback analysis.
- Add store-scoped alternate keys/FKs where cross-tenant references are possible.
- Define transaction boundaries for aggregate changes, inventory ledger and event outbox.
- Do not cascade-delete financial, order, inventory or audit history without explicit policy.
- Preserve immutable historical snapshots for order totals, product/variant identity, currency and delivery pricing.

### 7.3 Security and Privacy

- Merchant APIs require correct authenticated store membership and permission.
- CSRF protections continue to apply to state-changing same-origin requests.
- Exports, media and notification downloads require authorization on every request.
- Rate-limit expensive export/search/upload and sensitive mutation routes where appropriate.
- Redact PII and secrets from logs and traces.
- Validate upload content, not just browser-provided MIME type or extension.
- Protect against CSV formula injection and unsafe HTML/URL rendering.

### 7.4 Frontend

- Maintain Arabic RTL and English LTR behavior.
- Standardize loading, stale data, error, retry, empty, success and concurrency-conflict states.
- Prevent duplicate submission in the UI, but rely on backend idempotency/concurrency for correctness.
- Use semantic buttons/links, labels, accessible dialogs and keyboard navigation.
- Make filters and query state stable and shareable without exposing PII.

### 7.5 Observability

- Emit structured, correlated logs with StoreId, actor ID and entity ID where safe.
- Track business outcomes separately from HTTP success (e.g., bulk partial failure, export completion, reconciliation variance).
- Add metrics for export duration/size, notification delivery lag, failed event dispatch, import row failures and reconciliation discrepancies.

---

## 8. Standard Work Package Lifecycle (Mandatory)

Every implementation package follows the RetailFlow Engineering Methodology v1.5:

1. **Requirements & Tier:** exact business problem, current behavior, expected behavior, acceptance criteria, out-of-scope, dependencies and tier.
2. **Repository Baseline:** current branch/SHA, working-tree status, relevant files, dependencies, previous implementation and tests.
3. **Investigation & Root Cause:** trace UI → API → Application → Domain → Infrastructure → SQL; document existing invariants and regression risks.
4. **Official Research:** consult version-matched official docs/specifications and comparable implementations; record links and decision rationale.
5. **PoC/TDD RED:** reproduce the issue or prove the need; write the focused regression/acceptance test first where applicable.
6. **Design & Rollback:** API/DTO/domain/schema/event design, transaction, concurrency, idempotency, authorization, data compatibility and rollback/recovery plan.
7. **Implementation:** bounded changes only; no unrelated formatting or redesign.
8. **GREEN & Regression:** focused tests, domain tests, SQL integration, API, security/tenant isolation, concurrency, frontend tests and browser E2E according to risk.
9. **Independent Review:** inspect diff, test coverage, authorization and data effects independently of the implementer.
10. **Closure:** commit SHA, files changed, commands/results, screenshots/traces where relevant, migration evidence, residual risk and explicit verdict.

### Definition of Ready (DoR)

A package is not ready to implement until: problem is current and confirmed; business rules are written; dependencies are met; API/data impact is understood; official references are checked; tests and rollback strategy are defined; file ownership is clear.

### Definition of Done (DoD)

A package is not done until: acceptance criteria pass; no unrelated behavior regresses; relevant security/tenant/concurrency tests pass; browser verification is done where the UI changes; all docs/contracts/migrations are updated; diff is reviewed; CI result is tied to the final commit; and remaining limitations are declared.

## 9. Verification Matrix by Work Package

| Work Package | Domain Unit | SQL Integration / Migration | API / Security / Tenant | Frontend Component | Playwright / Axe | Concurrency / Idempotency |
|---|---:|---:|---:|---:|---:|---:|
| WP-MD-00 | Required | Required | Required | Required | Required | Required for current critical flows |
| WP-MD-01 | When behavior changes | N/A unless persistence changes | Route/accessibility checks | Required | Required | N/A unless controls submit mutations |
| WP-MD-02 | Required for state rules | Required | Required | Required | Required | Required for bulk mutations |
| WP-MD-03 | Required | Required for outbox | Required | Required | Required | Required for dedupe/replay |
| WP-MD-04 | Metric calculation tests | Required for query/export persistence | Required for tenant and download | Required | Required for export flow | Required for job retries |
| WP-MD-05 | Required | Required | Required | Required | Required | Required for stock/import job |
| WP-FIN-01 | Required | Required | Required | Required | Required | Critical |
| WP-OPS-01 | Required | Required | Critical | Required | Required | Required for audit dedupe |
| WP-RET-01 | Required | Required | Critical | Required | Required | Critical |
| WP-CUS-01 | Required | Required | Critical for PII | Required | Required | Required if segment snapshots/exports mutate |
| WP-MKT-01 | Critical pricing tests | Required | Critical | Required | Checkout E2E required | Critical for redemption limits |
| WP-DEL-01 | Required | Required | Critical checkout tests | Required | Checkout E2E required | Required for rule consistency |
| WP-INV-01 | Critical | Critical | Critical | Required | Required | Critical |
| WP-SEC-01 | Critical | Critical | Critical | Required | Required | Session/permission revocation required |
| WP-SCALE-01 | Critical | Critical | Critical | Required | Full commerce journey | Critical |

## 10. Explicitly Deferred — Do Not Add Without a Validated Need

- Payment-card processing, gateways, provider payouts and chargeback/dispute handling.
- Tax/VAT invoice engine until legal jurisdiction, registration and invoicing rules are established.
- Multiple currencies or merchant-editable currency changes without historical accounting design.
- Subscription billing, gift cards, loyalty points and store credit.
- Marketplace/multi-vendor seller settlements.
- Full ERP/accounting software replacement.
- GIS polygon routing, delivery fleet optimization and driver mobile app without an operating provider/use case.
- AI recommendations or predictive analytics before source-data quality and report semantics are stable.
- Cosmetic redesigns that do not solve a validated usability issue.

## 11. Official Reference Register

References below inform capability patterns and technical decisions; they do not replace RetailFlow-specific domain analysis.

### Merchant operations and catalog

- Shopify — [Viewing and filtering orders / saved views](https://help.shopify.com/en/manual/fulfillment/managing-orders/viewing-orders)
- Shopify — [Filtering orders and bulk actions](https://help.shopify.com/en/manual/fulfillment/managing-orders/viewing-orders/filtering-orders)
- Shopify — [Product CSV import](https://help.shopify.com/en/manual/products/import-export/import-products)
- Shopify — [Product CSV export](https://help.shopify.com/en/manual/products/import-export/export-products)
- Shopify — [Inventory CSV import/export](https://help.shopify.com/en/manual/inventory-and-locations/setup/inventory-csv)
- WooCommerce — [Analytics and sales reports](https://woocommerce.com/document/woocommerce-analytics/)
- WooCommerce — [Orders report and advanced filters](https://woocommerce.com/document/woocommerce-analytics/orders-report/)

### Customers, returns and discounts

- Shopify — [Customer segments and CSV export](https://help.shopify.com/en/manual/customers/customer-segmentation/manage-customer-segments)
- Shopify — [Customer administration](https://help.shopify.com/en/manual/customers)
- Shopify — [Returns and exchanges](https://help.shopify.com/en/manual/fulfillment/managing-orders/returns)
- Shopify — [Discount codes](https://help.shopify.com/en/manual/discounts/discount-methods/discount-codes)
- Shopify — [Discount combinations](https://help.shopify.com/en/manual/discounts/discount-combinations)
- Stripe — [Payout reconciliation reports](https://support.stripe.com/questions/find-what-transactions-were-included-in-or-impacted-by-a-payout-amount) (reference only; no Stripe integration is assumed)

### Technical quality

- W3C — [Web Content Accessibility Guidelines (WCAG) 2.2](https://www.w3.org/TR/wcag/)
- Microsoft — [ASP.NET Core SignalR](https://learn.microsoft.com/aspnet/core/signalr/)
- Microsoft — [SignalR authentication and authorization](https://learn.microsoft.com/aspnet/core/signalr/authn-and-authz)
- Microsoft — [Hosted services and background tasks](https://learn.microsoft.com/aspnet/core/fundamentals/host/hosted-services)

## 12. Immediate Execution Sequence

1. Finish and review GitHub Actions run `49736863044` for the recorded baseline SHA; triage the three currently observed SQL test failures and the pending Browser E2E/Axe job.
2. Complete `WP-MD-00` by reproducing and resolving any current blockers; update outdated dashboard discovery records to the actual branch/SHA. Do not change endpoint status codes or migration expectations solely to satisfy an assertion until the intended contract and schema history have been verified.
3. Start `WP-MD-01` only for confirmed accessibility/responsive defects and shared UI foundations, not a redesign.
4. Implement `WP-MD-02` Orders Workbench in small slices: deterministic sorting → saved views → safe bulk export → mutation preview/partial outcomes.
5. Design `WP-MD-03` event/outbox contract before adding live notifications.
6. Deliver `WP-MD-04` non-financial reports/exports; add finance/returns reports only after their source ledgers exist.
7. Implement `WP-MD-05` catalog bulk/import/media work with variant-safe matching and inventory-ledger integration.
8. Implement `WP-FIN-01` before any full refund/reconciliation claims.

**First implementation target:** `WP-MD-00 — Baseline, CI and release-quality gate`. No new business feature should be layered over an unresolved critical CI, migration, tenant-isolation, checkout or inventory-concurrency failure.
