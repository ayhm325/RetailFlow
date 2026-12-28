# ADR-018 — Owner Decision Proposal (`M0-OP4`)

**Status:** **`ADR-018 ACCEPTED (2026-12-27; AMENDED IN D6–D12 BY ACCEPTED ADR-019); M0-OP4 = CLOSED; PHASE 1.4 PROPOSED EXTENSIONS REGISTERED`** *(authoritative decision register for `D1–D6` + Phase 1.4 proposed decisions; `M0 = HOLD`, `M1 = BLOCKED`, `PRODUCTION_READINESS = BLOCKED`)*
**Updated:** `2026-12-28` *(Phase 1.4.1/1.4.2 reconciliation; Phase 1.4 reviewed source baseline `main` @ `dcedfe40c5f0656a5e61fe27f29702c6c612fb42`, current HEAD `e33f3a7ac3bc2100b136216d0733454b8426e1d3` with only `/web` `motion` dep bump; structure in [ADR-018-Target-Domain-Model.md](./ADR-018-Target-Domain-Model.md); sequencing in [ADR-018-Implementation-and-Migration-Roadmap.md](./ADR-018-Implementation-and-Migration-Roadmap.md); evidence in [ADR-018-Final-Review-Addendum.md](./ADR-018-Final-Review-Addendum.md))*
**Approval Source:** `OWNER_APPROVED_VIA_EXPLICIT_CONVERSATION` (`2026-12-23`)

> **Historical notice (original `2026-12-24` governance update — superseded `2026-12-27`):** The approval records in Sections 1, 1.1, and 1.2 describe decisions and governance status as they stood on `2026-12-23` / `2026-12-24` (when the Project Owner accepted [ADR-019](../02-architecture/adr/ADR-019-ADR-018-Model-C-Amendment.md) as a partial amendment of original `ADR-018` Decisions 6–12, approved Decisions 1, 3, 4, and 13, and approved scoped clarifications to Decisions 2 and 5). Statements in those historical records that formal `ADR-018` package acceptance and `M0-OP4` closure were pending were **superseded by formal `ADR-018` acceptance on `2026-12-27`** (`M0-OP4 = CLOSED`). Individual `2026-12-24` approvals did not — and acceptance still does not — authorize `M0 GO`, `M1`, migrations, or implementation (`M0 = HOLD`, `M1 = BLOCKED`, `PRODUCTION_READINESS = BLOCKED`).

---

## 1. Owner-Approved Decisions Register (`D1–D6`)

| ID | Decision Area | Approved Decision Summary | Owner Decision | Date |
|---|---|---|---|---|
| **D1** | `MerchantAccount` ownership | **`MerchantAccount 1:N Store`** is the top-level commercial ownership and tenant boundary. Every `Store` belongs to exactly one `MerchantAccount` (no `MerchantAccountStores` M:N entity). Multiple users manage a `Store` via scoped memberships. | **`APPROVED`** | `2026-12-23` |
| **D2** | `Store` operational scope | Each `Store` is an independent operational commerce scope (`Orders`, `OrderItems`, `Customers`, `Inventory`, `InventoryAdjustments`, `StockCount`, `Returns`, `Fulfillment`, `COD`/finance, `StoreSettings`). No automatic cross-Store sharing; consolidated reporting requires explicit authorization; cross-Store inventory sharing unsupported. Preserve `StoreId` & composite FKs. | **`APPROVED`** | `2026-12-23` |
| **D3** | Catalog & Product ownership (Model C) | Every active `Store` gets **exactly one Default `Catalog`** (`StoreCatalogs.IsDefault bit NOT NULL DEFAULT (0)`), and **a `Catalog` may be Default for at most one `Store` within its `MerchantAccount`** (both filtered unique indexes: `UX_StoreCatalogs_StoreId_IsDefault` & `UX_StoreCatalogs_MerchantAccountId_CatalogId_IsDefault`; indexes enforce at most one, provisioning/activation tx guarantees existence; deterministic dual-Store lock on transfer; **12** tests). Optional same-`MerchantAccount` Catalog sharing allowed **only as non-default** (`Product`/`ProductVariant` shared; explicit `StoreListings` required, no auto-publish). Editing shared canonical `Product` affects all attached Stores without altering Store prices/inventory/publication. | **`APPROVED`** | `2026-12-23` |
| **D4** | Identifiers, Taxonomy, Attributes & Pricing | Distinct **`GTIN`** (`GTIN-8`, `GTIN-12`/UPC, `GTIN-13`/EAN/JAN, `GTIN-14` — optional, GS1 validation; RetailFlow is **not** a GS1 allocator), **`MPN`** (manufacturer-defined; Brand ≠ Manufacturer), **`Catalog SKU`** (unique in Catalog when used), and **`Store SKU`** (unique in Store; controlled generation). Separate canonical taxonomy *(provider deferred)* from Store `Category` and typed attributes (`StoreListingAttributeValue`). Store-specific pricing: `StoreListing.Price`, `StoreVariantOffer.Price`, `CompareAtPriceMode = InheritListing | Override | None` (`InheritListing` inherits `StoreListing.CompareAtPrice`, `NULL` if absent). | **`APPROVED`** | `2026-12-23` |
| **D5** | Global Identity & Membership | **`AppUser → MerchantAccountMembership → StoreMembership`**. Multiple `MerchantAccounts` per user with different scoped roles (`Owner`, `Admin`, `Store Manager`, `Store Staff`; `Admin` ≠ unlimited `Owner`). Parent revocation invalidates child access at runtime/auth *(not enforced by SQL FK alone)*. Separate `StoreCustomerProfile` (`AppUserId` optional for guests; never auto-merged/globalized). Resource-based auth, least privilege, deny by default, server-side checks. | **`APPROVED`** | `2026-12-23` |
| **D6** | `SalesChannel` & `StockLocation` | Conceptually independent from `Store`; initially scoped to a single `Store` (`1:N` each), with explicit availability/fulfillment eligibility between them. Cross-Store shared inventory deferred. **Implementation deferred to Stage 4** (coordinated lifecycle design required). | **`APPROVED`** *(Deferred to Stage 4)* | `2026-12-23` |


## 1.1 Additional Owner-Approved Clarifications to Original ADR-018 (`2026-12-24`)

*Historical record (`2026-12-24`): These clarifications amended the interpretation and target-model detail of original `ADR-018` Decisions 2 and 5 without altering accepted `ADR-019` D1–D6 or authorizing `M1` implementation. The contemporaneous statement that full `ADR-018` package acceptance was pending was superseded on `2026-12-27` (`ADR-018` Accepted, `M0-OP4 = CLOSED`).*

| Original ADR-018 Decision | Owner-approved clarification | Owner Decision | Date |
|---|---|---|---|
| **Decision 2 — Store PrimaryVertical** | Each Store has one `StoreVerticalProfile` (1:1) with an effective `PrimaryVerticalId`, `SelectionStatus` (`Selected` / `NeedsSelection`), and versioned onboarding defaults. The profile's vertical must be in `StoreSupportedVerticals`; the Store's Default Catalog must match the profile's effective vertical; additional Catalogs may use other explicitly supported verticals. Existing Stores without an explicit merchant choice use a neutral `General Retail` fallback marked `NeedsSelection`, never inferred from names/slugs/sample data. New-store onboarding requires an explicit selection. Changing the selected PrimaryVertical is an audited operation that atomically provisions/replaces the Default Catalog and does not mutate shared Catalog classification or historical records. | **`OWNER_APPROVED_CLARIFICATION`** | `2026-12-24` |
| **Decision 5 — ProductGroup** | Retain `ProductGroup` as an optional Store-scoped storefront presentation grouping of distinct related Products, distinct from `ProductVariant`, `ProductCollection`, and sale Bundles/Kits. When implemented, `ProductGroupMembers` reference `StoreListings` using same-`StoreId` composite ownership; groups may include listings from different Catalogs attached to that Store. Physical schema/API/UI are deferred to a separate future work package after Stage 3B and an approved use-case brief. | **`OWNER_APPROVED_CLARIFICATION`** | `2026-12-24` |

**Approval source:** Project Owner explicit instruction in the RetailFlow engineering conversation on `2026-12-24` to implement the two recommendations in the post-ADR-019 architecture review.

---

## 1.2 Owner Decisions on Original ADR-018 Decisions 1, 3, 4, and 13 (`2026-12-24`)

*Historical record (`2026-12-24`): The Project Owner explicitly approved the four recommendations below in the RetailFlow engineering conversation on `2026-12-24`. At that date, they did not by themselves accept the full `ADR-018` package, close `M0-OP4`, approve `M0 GO`, or authorize `M1`. Formal `ADR-018` package acceptance and `M0-OP4` closure subsequently occurred on `2026-12-27`; `M0 GO`, `M1`, migrations, and implementation remain unauthorized.*

| Original ADR-018 decision | Owner-approved decision | Conditions / boundaries retained | Owner status | Date |
|---|---|---|---|---|
| **Decision 1 — vertical-neutral shared core** | Keep common commerce primitives and invariants shared across verticals; express genuine sector-specific facts and behavior through typed, explicitly owned, bounded capabilities/domain boundaries. | Keep Vertical distinct from StoreType, SalesChannel, tenant identity, and authorization. No per-vertical application/schema forks, scattered Product/API branches, opaque JSON for integrity-sensitive commerce facts, or arbitrary merchant code by implication. | `OWNER_APPROVED` | `2026-12-24` |
| **Decision 3 — explicit capabilities/modules** | Adopt the clarified distinction: Capability describes feature availability/activation at an explicit scope; Module is a code/domain ownership boundary. They are not necessarily one-to-one. Prefer a modular monolith in the existing RetailFlow deployment initially. | Separate platform availability, vertical defaults, scoped enablement/configuration, any future commercial entitlement, and user/resource authorization. Vertical defaults and UI toggles never grant permission. No generic registry/plugin loader/microservices until a concrete use case justifies them. | `OWNER_APPROVED` | `2026-12-24` |
| **Decision 4 — optional Electronics starter taxonomy** | Keep explicit, optional, blank-by-default, additive-only starter provisioning. | Current helper creates Store Categories and Brands only. Sequential idempotence is tested; partial pre-existing customization and concurrent invocation are not. Before exposing concurrent/retriable provisioning, require per-Store serialization or bounded retry/reconciliation plus integration tests. This is an acceptance boundary for future exposure, not a demand to add production locking in this documentation PR. | `OWNER_APPROVED` | `2026-12-24` |
| **Decision 13 — authoritative references** | Adopt the authority/evidence hierarchy: accepted ADRs govern approved target decisions; Target Domain Model is proposed logical design; Roadmap is planning only; exact source/migrations prove repository implementation; authorized read-only DB evidence proves live database state; older conflicting research remains historical/supporting. | Do not substitute target documentation for code/schema evidence or repository model snapshots for live database verification. Formal package sign-off remains separate. | `OWNER_APPROVED` | `2026-12-24` |

The independent evidence and rationale remain in [ADR-018-Post-ADR019-Architecture-Review.md](./ADR-018-Post-ADR019-Architecture-Review.md). *(Historical note: as of `2026-12-27`, the complete `ADR-018` document package is **Accepted** and `M0-OP4` is **`CLOSED`**.)*

## 2. Explicit Scope Boundaries & Unchanged States

- **What the recorded decision approvals do NOT authorize:** EF Core migrations, application code changes, database changes, `AspNetUsers` email merges, Brand consolidation, `M0 GO`, or starting `M1`. `M0 GO` and `M1` authorization remain separate gates.
- **Unresolved technical specification items (NOT new Owner Decisions — implementation-brief follow-ups):**
  - Live duplicate-email collision count in `AspNetUsers` remains **`UNKNOWN`** until an authorized read-only DB audit executes.
  - External canonical taxonomy provider selection.
  - **`D4` SKU/GTIN/MPN follow-ups:** `Catalog SKU` uniqueness must span all SKU-bearing `Product` + `ProductVariant` identities within a `Catalog`; `Store SKU` uniqueness must span `StoreListings` + `StoreVariantOffers` within the same `Store` (not separate table-local namespaces); define how `ProductSkuRegistry` (or replacement) enforces those scopes; define `Manufacturer` identity & `MPN` uniqueness scope (`Brand` ≠ `Manufacturer`); define how the same valid `GTIN` may appear in independent `Catalogs` without auto-merging separately owned `Product` records (optional `GTIN`/`MPN` + no-auto-merge preserved).
  - **`Region / Market`** (country, currency, language, tax, shipping, commercial market rules) restored as a deferred Store-scoped capability *(NOT a Tenant, NOT an expansion of `D1–D6`)*.
  - Stage 3B implementation-discovery items (`CustomerReturnItems.RestockedVariantId`, `ProductOptions`/`Values`, `ProductImages → MediaAssets`) remain open for the Stage 3B brief.
- **Key risks acknowledged:** Stage 2 (`Identity` / `Auth` / `Membership` / `Tenant Isolation`) is **`MEDIUM–HIGH / TIER 3`**; Stage 3B cutover (`22` Product/Variant/Option composite FKs + `2` `ProductSkuRegistry` triggers + `OrderItem` Combined A+B + `InventoryItem` Option A) is **`HIGH` risk** requiring expand-and-contract + parity verification + rollback plan.
- **M1 entry conditions:**
  - *Already satisfied (`2026-12-27`):* (1) explicit Owner acceptance of the full `ADR-018` package; (2) `M0-OP4` gate formally closed.
  - *Still blocking:* (3) `M0` formally approved `GO`; (4) required owner/implementation-specific decisions (`F-02`, `F-03`, `F-04`, Phase 1.4 proposals in Section 1.3 where applicable); (5) implementation-specific brief approved; and (6) security, backup/restore, migration, and rollback evidence available. *(`M0-OP3` local approval does NOT establish Production Readiness.)*

## 1.3 Phase 1.4 Proposed Commerce Domain Specification v1 Decisions (`2026-12-28` — Not Yet Accepted)

These proposals extend the canonical logical design in [ADR-018-Target-Domain-Model.md](./ADR-018-Target-Domain-Model.md) (Section 5). **None of these are Accepted or authorized for implementation.**

| Proposal Area | Recommended Direction | Status |
|---|---|---|
| **CatalogProductType** | Copy-on-provision from optional `PlatformProductTypeTemplate` into catalog-owned `CatalogProductType`; every `Product` references one type (incl. lightweight `General`). | `RECOMMENDED — OWNER APPROVAL REQUIRED` |
| **Attribute Storage** | Hybrid Typed Relational (typed relational value storage + filtered B-tree indexes; bounded JSON only for validation schemas/metadata/section settings). | `RECOMMENDED — OWNER APPROVAL REQUIRED` |
| **FacetConfiguration** | Separate Store/Category discovery policy (visibility, operator, order) from `CatalogAttributeDefinition.IsFilterable`; variant-aware multi-option matching. | `RECOMMENDED — OWNER APPROVAL REQUIRED` |
| **ProductTaxonomy** | Platform-owned internal neutral taxonomy tree initially; external taxonomy provider deferred. | `RECOMMENDED — OWNER APPROVAL REQUIRED` |
| **Default Catalog Sharing (`ADR-019` D3)** | Consider allowing multiple compatible same-account `Store`s to share one Default `Catalog` (dropping `UX_StoreCatalogs_MerchantAccountId_CatalogId_IsDefault`). | `ADR AMENDMENT REQUIRED` |
| **UoM & Quantity Precision** | Evaluate widening `Quantity`/`OnHand`/`Reserved` from `int` to `decimal(18, 3)` (separate from `decimal(19, 4)` money precision) for variable-weight Grocery vs. keeping `int` (packaged-only MVP). | `OPEN` / `RECOMMENDED — OWNER APPROVAL REQUIRED` |
| **Open `ADR-019` Findings (`F-02`, `F-03`, `F-04`)** | `F-02` (`Product.CatalogId` immutability), `F-03` (Draft Store Default Catalog), `F-04` (Historical `OrderItems` snapshot integrity). | `OPEN` |

---

### Governance Status (Current as of `2026-12-28`)
- `M0 = HOLD`
- `M0-OP3 = OWNER_APPROVED_LOCAL_ONLY` (`LOCAL_NON_PRODUCTION` `RPO: 24 h max`, `RTO: 4 h max`, `2026-12-23`)
- `M0-OP4 = CLOSED` *(accepted `ADR-018` package on `2026-12-27`, amended in D6–D12 by accepted `ADR-019`)*
- `ADR-018 = ACCEPTED (2026-12-27)` | `ADR-019 = ACCEPTED (2026-12-24)`
- `M1 = BLOCKED`
- `PRODUCTION_READINESS = BLOCKED`
