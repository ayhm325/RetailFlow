# ADR-018 — Owner Decision Proposal (`M0-OP4`)

**Status:** **`PROPOSED — D1–D6 OWNER-APPROVED (2026-12-23); ORIGINAL ADR-018 DECISIONS 2 AND 5 CLARIFICATIONS OWNER-APPROVED (2026-12-24); FULL ADR ACCEPTANCE PENDING`** *(original `ADR-018` remains `Proposed`; `M0-OP4` remains `PENDING_OWNER_DECISION` pending final document review)*  
**Updated:** `2026-12-24` *(authoritative owner decision register for `D1–D6`; structure in [ADR-018-Target-Domain-Model.md](./ADR-018-Target-Domain-Model.md); sequencing in [ADR-018-Implementation-and-Migration-Roadmap.md](./ADR-018-Implementation-and-Migration-Roadmap.md); evidence in [ADR-018-Final-Review-Addendum.md](./ADR-018-Final-Review-Addendum.md))*  
**Approval Source:** `OWNER_APPROVED_VIA_EXPLICIT_CONVERSATION` (`2026-12-23`)

> **Governance update (2026-12-24):** The Project Owner formally accepted [ADR-019](../02-architecture/adr/ADR-019-ADR-018-Model-C-Amendment.md) as a partial amendment of original ADR-018 Decisions 6–12. The D1–D6 register below records those accepted amendment decisions; it does **not** mean the original ADR-018 complete 13-point package is accepted. Original ADR-018 Decisions 1, 3, 4, and 13 still require final reconciliation and explicit full-package acceptance; the clarifications to original Decisions 2 and 5 are owner-approved but do not accept the complete package. Current engineering assessment and owner clarifications are recorded in [ADR-018-Post-ADR019-Architecture-Review.md](./ADR-018-Post-ADR019-Architecture-Review.md). M0-OP4 remains pending; M0=HOLD; M1=BLOCKED.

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

These two clarifications amend only the interpretation and target-model detail of original ADR-018 Decisions 2 and 5. They do not change the already accepted ADR-019 D1–D6, do not accept the full ADR-018 package, and do not authorize M1 implementation.

| Original ADR-018 Decision | Owner-approved clarification | Owner Decision | Date |
|---|---|---|---|
| **Decision 2 — Store PrimaryVertical** | Each Store has one `StoreVerticalProfile` (1:1) with an effective `PrimaryVerticalId`, `SelectionStatus` (`Selected` / `NeedsSelection`), and versioned onboarding defaults. The profile's vertical must be in `StoreSupportedVerticals`; the Store's Default Catalog must match the profile's effective vertical; additional Catalogs may use other explicitly supported verticals. Existing Stores without an explicit merchant choice use a neutral `General Retail` fallback marked `NeedsSelection`, never inferred from names/slugs/sample data. New-store onboarding requires an explicit selection. Changing the selected PrimaryVertical is an audited operation that atomically provisions/replaces the Default Catalog and does not mutate shared Catalog classification or historical records. | **`OWNER_APPROVED_CLARIFICATION`** | `2026-12-24` |
| **Decision 5 — ProductGroup** | Retain `ProductGroup` as an optional Store-scoped storefront presentation grouping of distinct related Products, distinct from `ProductVariant`, `ProductCollection`, and sale Bundles/Kits. When implemented, `ProductGroupMembers` reference `StoreListings` using same-`StoreId` composite ownership; groups may include listings from different Catalogs attached to that Store. Physical schema/API/UI are deferred to a separate future work package after Stage 3B and an approved use-case brief. | **`OWNER_APPROVED_CLARIFICATION`** | `2026-12-24` |

**Approval source:** Project Owner explicit instruction in the RetailFlow engineering conversation on `2026-12-24` to implement the two recommendations in the post-ADR-019 architecture review.

---

## 1.2 Engineering Review of Remaining Original ADR-018 Decisions

The following are **engineering recommendations only**. They are not owner approvals, do not change the status of the original ADR-018 clauses, and do not authorize implementation.

| Original ADR-018 decision | Independent engineering recommendation | Conditions / boundaries | Owner status |
|---|---|---|---|
| **Decision 1 — vertical-neutral shared core** | **Recommend acceptance.** Keep common commerce primitives and invariants shared across verticals; express true sector differences through typed, explicitly owned capabilities rather than per-vertical application/schema forks or scattered Product/API branches. | Keep Vertical distinct from StoreType, SalesChannel, tenant identity, and authorization. Do not use opaque JSON for integrity-sensitive commerce facts or permit arbitrary merchant code by implication. | `PENDING_OWNER_ACCEPTANCE` |
| **Decision 3 — explicit capabilities/modules** | **Recommend acceptance with clarified terminology.** Capability is a feature availability/activation concept; Module is a code/domain ownership boundary. They are related but not necessarily one-to-one. Start with a modular monolith in the existing RetailFlow deployment. | Separate platform availability, vertical defaults, scoped enablement/configuration, future commercial entitlement, and user/resource authorization. Vertical defaults and UI toggles never grant permission. No generic registry/plugin loader/microservices until a concrete use case justifies them. | `PENDING_OWNER_ACCEPTANCE` |
| **Decision 4 — optional Electronics starter taxonomy** | **Recommend acceptance.** Keep explicit, optional, blank-by-default, additive-only starter provisioning. | Current helper creates Store Categories and Brands only. Sequential repeat behavior is tested; partial pre-existing customization and concurrent invocation are not. Unique indexes prevent duplicate persisted slugs but do not guarantee concurrent calls both succeed. Require per-Store serialization or a bounded retry/reconciliation protocol plus integration tests before exposing concurrent provisioning. | `PENDING_OWNER_ACCEPTANCE` |
| **Decision 13 — authoritative references** | **Recommend acceptance.** Use accepted ADR-019 for amended original Decisions 6–12; keep the owner-approved D2/D5 clarifications scoped; make the Target Domain Model the proposed logical design and the Roadmap a planning artifact only. | Separate approved target decisions from actual source/migration evidence and from live-database evidence. Older ERD/research documents remain historical/supporting where non-conflicting. No implementation authorization follows from reference reconciliation. | `PENDING_OWNER_ACCEPTANCE` |

The detailed evidence and conflict hierarchy are recorded in [ADR-018-Post-ADR019-Architecture-Review.md](./ADR-018-Post-ADR019-Architecture-Review.md). The four original decisions above remain Proposed until the Project Owner explicitly accepts the complete reconciled ADR-018 package.

## 2. Explicit Scope Boundaries & Unchanged States

- **What `D1–D6` approval does NOT authorize:** EF Core migrations, application code changes, database changes, `AspNetUsers` email merges, Brand consolidation, or starting M1. *(Full `ADR-018` acceptance is a separate step after final document reconciliation review.)*
- **Unresolved technical specification items (NOT new Owner Decisions — implementation-brief follow-ups):**
  - Live duplicate-email collision count in `AspNetUsers` remains **`UNKNOWN`** until an authorized read-only DB audit executes.
  - External canonical taxonomy provider selection.
  - **`D4` SKU/GTIN/MPN follow-ups:** `Catalog SKU` uniqueness must span all SKU-bearing `Product` + `ProductVariant` identities within a `Catalog`; `Store SKU` uniqueness must span `StoreListings` + `StoreVariantOffers` within the same `Store` (not separate table-local namespaces); define how `ProductSkuRegistry` (or replacement) enforces those scopes; define `Manufacturer` identity & `MPN` uniqueness scope (`Brand` ≠ `Manufacturer`); define how the same valid `GTIN` may appear in independent `Catalogs` without auto-merging separately owned `Product` records (optional `GTIN`/`MPN` + no-auto-merge preserved).
  - **`Region / Market`** (country, currency, language, tax, shipping, commercial market rules) restored as a deferred Store-scoped capability *(NOT a Tenant, NOT an expansion of `D1–D6`)*.
  - Stage 3B implementation-discovery items (`CustomerReturnItems.RestockedVariantId`, `ProductOptions`/`Values`, `ProductImages → MediaAssets`) remain open for the Stage 3B brief.
- **Key risks acknowledged:** Stage 2 (`Identity` / `Auth` / `Membership` / `Tenant Isolation`) is **`MEDIUM–HIGH / TIER 3`**; Stage 3B cutover (`22` Product/Variant/Option composite FKs + `2` `ProductSkuRegistry` triggers + `OrderItem` Combined A+B + `InventoryItem` Option A) is **`HIGH` risk** requiring expand-and-contract + parity verification + rollback plan.
- **M1 entry conditions (all required):** (1) explicit Owner acceptance of the full `ADR-018` package, (2) `M0` formally approved `GO`, (3) `M0-OP4` gate formally closed, (4) required owner authorizations obtained, (5) implementation-specific brief approved, and (6) recovery/rollback evidence available. *(`M0-OP3` local approval does NOT establish Production Readiness.)*

### Governance Status (Formal Gates Unchanged)
- `M0 = HOLD`
- `M0-OP3 = OWNER_APPROVED_LOCAL_ONLY` (`LOCAL_NON_PRODUCTION` `RPO: 24 h max`, `RTO: 4 h max`, `2026-12-23`)
- `M0-OP4 = PENDING_OWNER_DECISION` *(D1–D6 approved `2026-12-23`; original ADR-018 Decisions 2 and 5 clarifications approved `2026-12-24`; gate remains open until remaining package reconciliation, independent final review, and full ADR acceptance)*
- `ADR-018 = PROPOSED`
- `M1 = BLOCKED`
- `PRODUCTION_READINESS = BLOCKED`
- **Review readiness:** **`READY_FOR_FINAL_DOCUMENT_REVIEW`** *(NOT `ADR_ACCEPTED`, `M0_GO`, `M1_READY`, or `PRODUCTION_READY`)*
