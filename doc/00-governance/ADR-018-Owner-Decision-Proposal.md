# ADR-018 — Owner Decision Proposal (`M0-OP4`)

**Status:** **`ADR-019 D1–D6 ACCEPTED (2026-12-23); ORIGINAL ADR-018 DECISIONS 1–5 AND 13 OWNER-APPROVED (2026-12-24; D2/D5 AS CLARIFICATIONS); ORIGINAL DECISIONS 6–12 SUPERSEDED BY ADR-019; FORMAL FULL ADR-018 PACKAGE ACCEPTANCE PENDING`** *(ADR-018 remains `Proposed`; M0-OP4 remains open pending final consistency review and formal package sign-off)*  
**Updated:** `2026-12-24` *(authoritative owner decision register for `D1–D6`; structure in [ADR-018-Target-Domain-Model.md](./ADR-018-Target-Domain-Model.md); sequencing in [ADR-018-Implementation-and-Migration-Roadmap.md](./ADR-018-Implementation-and-Migration-Roadmap.md); evidence in [ADR-018-Final-Review-Addendum.md](./ADR-018-Final-Review-Addendum.md))*  
**Approval Source:** `OWNER_APPROVED_VIA_EXPLICIT_CONVERSATION` (`2026-12-23`)

> **Governance update (2026-12-24):** The Project Owner accepted [ADR-019](../02-architecture/adr/ADR-019-ADR-018-Model-C-Amendment.md) as a partial amendment of original ADR-018 Decisions 6–12. The Project Owner separately approved original ADR-018 Decisions 1, 3, 4, and 13 on 2026-12-24, and previously approved the scoped clarifications to original Decisions 2 and 5. Therefore every surviving original ADR-018 decision clause (1–5 and 13) now has an owner decision, while original clauses 6–12 are governed by accepted ADR-019. This records approval of the decision content, **not yet formal acceptance of the complete ADR-018 document package**. ADR-018 remains Proposed and M0-OP4 remains open until the final consistency review and separate package sign-off. M0=HOLD; M1=BLOCKED.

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

## 1.2 Owner Decisions on Original ADR-018 Decisions 1, 3, 4, and 13 (`2026-12-24`)

The Project Owner explicitly approved the following four recommendations in the RetailFlow engineering conversation on `2026-12-24`. The approvals are limited to the decision content and boundaries below. They do not by themselves constitute formal acceptance of the complete ADR-018 document package, close M0-OP4, approve M0 GO, or authorize M1.

| Original ADR-018 decision | Owner-approved decision | Conditions / boundaries retained | Owner status | Date |
|---|---|---|---|---|
| **Decision 1 — vertical-neutral shared core** | Keep common commerce primitives and invariants shared across verticals; express genuine sector-specific facts and behavior through typed, explicitly owned, bounded capabilities/domain boundaries. | Keep Vertical distinct from StoreType, SalesChannel, tenant identity, and authorization. No per-vertical application/schema forks, scattered Product/API branches, opaque JSON for integrity-sensitive commerce facts, or arbitrary merchant code by implication. | `OWNER_APPROVED` | `2026-12-24` |
| **Decision 3 — explicit capabilities/modules** | Adopt the clarified distinction: Capability describes feature availability/activation at an explicit scope; Module is a code/domain ownership boundary. They are not necessarily one-to-one. Prefer a modular monolith in the existing RetailFlow deployment initially. | Separate platform availability, vertical defaults, scoped enablement/configuration, any future commercial entitlement, and user/resource authorization. Vertical defaults and UI toggles never grant permission. No generic registry/plugin loader/microservices until a concrete use case justifies them. | `OWNER_APPROVED` | `2026-12-24` |
| **Decision 4 — optional Electronics starter taxonomy** | Keep explicit, optional, blank-by-default, additive-only starter provisioning. | Current helper creates Store Categories and Brands only. Sequential idempotence is tested; partial pre-existing customization and concurrent invocation are not. Before exposing concurrent/retriable provisioning, require per-Store serialization or bounded retry/reconciliation plus integration tests. This is an acceptance boundary for future exposure, not a demand to add production locking in this documentation PR. | `OWNER_APPROVED` | `2026-12-24` |
| **Decision 13 — authoritative references** | Adopt the authority/evidence hierarchy: accepted ADRs govern approved target decisions; Target Domain Model is proposed logical design; Roadmap is planning only; exact source/migrations prove repository implementation; authorized read-only DB evidence proves live database state; older conflicting research remains historical/supporting. | Do not substitute target documentation for code/schema evidence or repository model snapshots for live database verification. Formal package sign-off remains separate. | `OWNER_APPROVED` | `2026-12-24` |

The independent evidence and rationale remain in [ADR-018-Post-ADR019-Architecture-Review.md](./ADR-018-Post-ADR019-Architecture-Review.md). **Formal acceptance of the complete ADR-018 document package remains pending** until the final cross-document consistency review is complete and the package is separately signed off.

## 2. Explicit Scope Boundaries & Unchanged States

- **What the recorded decision approvals do NOT authorize:** EF Core migrations, application code changes, database changes, `AspNetUsers` email merges, Brand consolidation, M0 GO, or starting M1. Formal full-package ADR-018 acceptance, M0-OP4 closure, M0 GO, and M1 authorization remain separate gates.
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
- `M0-OP4 = PENDING_FORMAL_PACKAGE_ACCEPTANCE` *(ADR-019 D1–D6 accepted; all surviving original ADR-018 decision clauses 1–5 and 13 owner-approved within their recorded scope; gate remains open until final cross-document consistency review and separate formal full-package acceptance)*
- `ADR-018 = PROPOSED`
- `M1 = BLOCKED`
- `PRODUCTION_READINESS = BLOCKED`
- **Review readiness:** **`READY_FOR_FINAL_DOCUMENT_REVIEW`** *(NOT `ADR_ACCEPTED`, `M0_GO`, `M1_READY`, or `PRODUCTION_READY`)*
