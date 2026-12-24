# M0-OP4 — ADR-018 Post-ADR-019 Architecture Review

**Review status:** `UPDATED — ORIGINAL ADR-018 DECISIONS 2 AND 5 CLARIFICATIONS OWNER-APPROVED; FULL PACKAGE REVIEW OPEN`  
**Decision status:** `PARTIAL OWNER APPROVAL — ORIGINAL ADR-018 DECISIONS 2 AND 5 CLARIFICATIONS ACCEPTED (2026-12-24); NO FULL ADR-018 ACCEPTANCE`  
**Review date:** 2026-12-24  
**Repository:** `ayhm325/RetailFlow`  
**Reviewed baseline:** `main` @ `f129f0b0fd90138ebac63e2f703b26cd486ec61d`  
**PR #131:** merged at `56317c16bc585d0260285d23aa5dc281063a98ab`; its complete CI run `51561306211` passed.  
**Current-main CI:** Run `51564065631` was still in progress when this review was recorded; Security/Supply Chain run `51564065767` passed.  
**Scope:** Governance, architecture, current-code and documentation reconciliation only. No production code, database schema, migration, environment, or operational configuration changed.

> This is an independent engineering recommendation for the Project Owner. It does **not** mark ADR-018 Accepted, close M0-OP4, authorize M0 GO, authorize M1, or establish Production Readiness.

---

## 1. Executive conclusion

The accepted [ADR-019](../02-architecture/adr/ADR-019-ADR-018-Model-C-Amendment.md) is now the binding architecture authority for original ADR-018 Decisions 6–12. Its approved D1–D6 establish:

- `MerchantAccount 1:N Store` as the commercial ownership / tenant boundary, with Store retained as the independent operational commerce scope.
- Model C: MerchantAccount-owned Catalogs and canonical Products/Variants, attached to Stores through StoreCatalogs, StoreListings, and StoreVariantOffers.
- Membership-based identity and authorization, distinct from customer profiles.
- Store-specific prices, listings, inventory, and operational records.
- SalesChannel and StockLocation as distinct concepts, with implementation deferred to Stage 4.

This resolves the former ADR-record authority contradiction. The Project Owner has now also approved the clarifications to original ADR-018 Decisions 2 and 5 described in Sections 4.2 and 4.5. Original Decisions 1, 3, 4, and 13 still require final review; the full ADR-018 package remains Proposed and M0-OP4 is not closed.

**Engineering recommendation:** retain Model C as the already owner-approved target for Decisions 6–12; do not reopen or silently weaken it. The D2 and D5 clarifications are approved and must be reflected consistently in ADR-018, the Target Domain Model, and the Roadmap. Complete M0-OP4 by reviewing original Decisions 1, 3, 4, and 13, reconciling all supporting artifacts, and obtaining explicit Project Owner acceptance of the complete amended ADR-018 package. Only then should the separate M0 GO gate be evaluated.

## 2. Authority and decision boundary

| Artifact / item | Current authority | Treatment in this review |
|---|---|---|
| ADR-019 | **Accepted** — partial amendment of ADR-018 Decisions 6–12 | Binding for its amended clauses. |
| ADR-018 | **Proposed** as a complete package | Original Decisions 1, 3, 4, and 13 remain open for review; clarifications to Decisions 2 and 5 are owner-approved (2026-12-24) but do not accept the complete package. |
| ADR-018-F-01 | **Closed** | This is the ADR-record authority contradiction only. |
| M0-OP4 | **PENDING_OWNER_DECISION** | Remains open until remaining decision reconciliation, independent consistency review, and explicit full-package owner acceptance. |
| M0 | **HOLD** | No GO decision is made here. |
| M1 | **BLOCKED** | No migration planning or implementation is authorized by this review. |
| Production Readiness | **BLOCKED** | No production-readiness claim is made. |
| M0 Risk Register F-01 | **Critical — Unsafe destination DB cleanup** | Separate from ADR-018-F-01; remains independently governed. |

The older wording “Store remains the tenant and defer MerchantAccount” is superseded only where it conflicts with accepted ADR-019 D1/D5. Store remains the operational scope and `StoreId` remains on operational records; this is not a return to Store-as-commercial-tenant.

## 3. Current implementation baseline — observed, not inferred

The reviewed source snapshot is the current `main` commit shown in the header. The implementation is **not yet Model C**:

| Concern | Current source evidence | Assessment |
|---|---|---|
| MerchantAccount | Current `RetailFlowDbContext` exposes 42 DbSet declarations and no `MerchantAccount`, `MerchantAccountMembership`, `StoreMembership`, `Catalog`, `StoreCatalog`, `StoreListing`, or `StoreVariantOffer` set. | Model C is a target design, not implemented schema. |
| Store ownership | `Store` has no `MerchantAccountId` or PrimaryVertical property. | Stage 1 is not implemented. |
| Identity | `RetailFlowIdentityUser.StoreId` remains nullable and is the current store association. | Global AppUser + memberships are not implemented. |
| Tenant authorization | `TenantClaimMatchEndpointFilter` compares the request's `store_id` claim with the resolved Store. | The current filter expresses a single active Store context per request; it does not implement the accepted future MerchantAccount/Store membership authorization model. |
| Invitations | `MerchantInvitationConfiguration` retains `CK_MerchantInvitations_Role = [Role] = 2`. | Current invitation contract remains MerchantOwner-only. |
| Query filters | Current `RetailFlowDbContext.OnModelCreating` contains no `HasQueryFilter` configuration; a repository code search also returned no source-code matches. | Do not assume default query-level tenant filtering exists; repeat the full source scan before M1. |
| Vertical starter | `ElectronicsCatalogDefaults` is documented as optional and additive-only; it is not automatically invoked by Store creation. | This matches ADR-018 Decision 4's blank-by-default principle. |

### 3.1 Current schema-count reconciliation

The current `RetailFlowDbContext.cs` contains **42 DbSet declarations**. The current model snapshot contains **49 `ToTable` mappings**. The later `20261223195940_AddPlatformAuditLogs` migration adds the `PlatformAuditLogs` table and three indexes.

Consequently, historical documents that describe the earlier `48 EF tables / 41 DbSets` baseline must not present those counts as current. This review does not re-certify the live database, re-count every FK, or claim that production has applied the latest migration. Historical FK and SKU-trigger counts remain historical until a repeatable current-source and authorized database reconciliation is recorded.

**Source paths inspected:**
- `src/RetailFlow.Infrastructure/Persistence/RetailFlowDbContext.cs`
- `src/RetailFlow.Infrastructure/Persistence/Migrations/RetailFlowDbContextModelSnapshot.cs`
- `src/RetailFlow.Infrastructure/Persistence/Migrations/20261223195940_AddPlatformAuditLogs.cs`
- `src/RetailFlow.Domain/Stores/Store.cs`
- `src/RetailFlow.Infrastructure/Identity/RetailFlowIdentityUser.cs`
- `src/RetailFlow.Api/Hosting/TenantClaimMatchEndpointFilter.cs`
- `src/RetailFlow.Infrastructure/Persistence/Configurations/MerchantInvitationConfiguration.cs`
- `src/RetailFlow.Infrastructure/Catalog/ElectronicsCatalogDefaults.cs`

## 4. Review of original ADR-018 Decisions 1–5

### 4.1 Decision 1 — vertical-neutral shared commerce core

**Finding:** sound and consistent with the approved multi-vertical product direction.

**Recommendation:** retain. Shared primitives should remain vertical-neutral; sector-specific behavior should be expressed through bounded capabilities/modules with explicit enablement and validated configuration. Do not turn the shared Product entity or universal API contracts into a collection of sector-specific columns and branches.

**Required clarification for full acceptance:** define the boundary between a capability/module and a tenant-specific configuration value. The ADR should require explicit module ownership, versioned configuration/schema contracts where applicable, and authorization/tenant scoping. It should not imply that arbitrary merchant code or executable extensions are supported.

### 4.2 Decision 2 — Store PrimaryVertical profile

**Finding:** the product intent is valid, but the current ADR wording and the Model C target artifacts do not state one consistent relationship.

- Original Decision 2 says each Store has a PrimaryVertical profile for onboarding defaults, taxonomy suggestions, and capability defaults; it is not a permanent restriction on the categories the merchant may sell.
- The current Model C Target Domain Model classifies a canonical Catalog with `Catalog.PrimaryVerticalId` and separately records allowed verticals through `StoreSupportedVerticals`.
- A Store may attach compatible Catalogs from more than one vertical. The current Model C target document does not define where the Store-level onboarding PrimaryVertical is persisted.

**Owner-approved clarification (`2026-12-24`):**

1. Retain a one-to-one **`StoreVerticalProfile`** for each Store, with `PrimaryVerticalId`, selection state (for example `Selected` / `NeedsSelection`), and versioned onboarding defaults.
2. Keep `Catalog.PrimaryVerticalId` as the canonical classification of each Catalog; do not derive the Store's onboarding PrimaryVertical from whichever Catalog happens to be default.
3. Keep `StoreSupportedVerticals(StoreId, VerticalId)` as the explicit allow-list of verticals that a Store may attach.
4. Require the Store's default Catalog vertical to match its selected `StoreVerticalProfile.PrimaryVerticalId`.
5. Permit additional non-default Catalog attachments from other verticals only when the vertical is explicitly enabled for that Store.
6. Keep `StoreType` (Physical / OnlineOnly) separate from commerce vertical.

**Accepted target rule:** persist the onboarding choice in a one-to-one `StoreVerticalProfile`, independent of the Default Catalog record. The profile stores an effective vertical, selection status, and versioned onboarding defaults. For legacy Stores, the neutral `General Retail` fallback is a technical placeholder marked `NeedsSelection`, not an inferred or merchant-selected business sector. New Stores must explicitly choose a vertical. The profile's effective vertical must exist in `StoreSupportedVerticals`; the Default Catalog must match that vertical; additional Catalogs may use other supported verticals. Changing a selected PrimaryVertical is an explicit, audited operation that atomically provisions/replaces the Default Catalog and never mutates the vertical classification of a shared Catalog or historical commerce records.

This clarification is recorded in [ADR-018](../02-architecture/adr/ADR-018-Multi-Vertical-Commerce-Core-and-Catalog.md), the [Target Domain Model](./ADR-018-Target-Domain-Model.md), and the [Implementation Roadmap](./ADR-018-Implementation-and-Migration-Roadmap.md). It does not authorize their physical implementation.

### 4.3 Decision 3 — explicit capabilities/modules

**Finding:** sound and aligned with a vertical-neutral core.

**Recommendation:** retain with a clear separation between:
- platform-supported capability definitions;
- vertical-to-capability defaults;
- Store-level enablement/overrides;
- module-owned domain behavior and persistence.

A Store name, slug, URL, theme, or `StoreType` must not be used as a proxy for vertical or capability authorization. A UI toggle alone must never grant server-side capability access.

### 4.4 Decision 4 — optional Electronics starter taxonomy

**Finding:** consistent with current implementation.

The current helper is optional, blank-by-default, and additive-only; its comments explicitly state that it is not auto-invoked during Store creation and must not overwrite merchant customizations. The corresponding `ElectronicsCatalogDefaultsTests` source exists.

**Recommendation:** retain. The acceptance contract should preserve:
- a newly created Store has no forced electronics taxonomy;
- explicit provisioning is idempotent;
- existing merchant names, hierarchy, sort order, descriptions, images, and icons are not overwritten;
- the feature remains a template/provisioning capability, not an Electronics-only domain assumption.

The presence of a test file is not, by itself, a substitute for recording a passing test run when this requirement is formally closed.

### 4.5 Decision 5 — Attribute, Option, Variant, ProductGroup

**Finding:** Attribute, Option, and Variant have compatible definitions under the accepted Catalog/Store ownership split. ProductGroup is explicitly named in original ADR-018 Decision 5 and has a distinct conceptual definition in the historical target ERD. The Project Owner has now approved its Store-scoped presentation semantics and deferral; the current Model C Target Domain Model records the proposed keys/FKs and future-work boundary, while physical schema/API implementation remains deferred.

The supporting ERD defines `ProductGroup/ProductGroupMember` as an optional grouping of **distinct related Products/models for one storefront presentation** when those Products are not true variants of the same Product. The owner-approved Model C clarification implements that concept at the Store selling layer by referencing StoreListings. It explicitly distinguishes ProductGroup from both:
- **ProductVariant:** a valid, purchasable combination of option values belonging to one Product;
- **ProductCollection/ProductCollectionItem:** a merchandising grouping such as New Arrivals, Summer Offers, or Best Sellers.

These are three different concepts and must not be collapsed into one generic grouping table.

**Owner-approved clarification (`2026-12-24`):** retain ProductGroup as a distinct, optional Store-scoped storefront presentation concept for distinct related Products/models that are not variants of the same Product. When implemented, `ProductGroupMembers` reference Store-scoped `StoreListings` using same-`StoreId` composite ownership. A group may include listings from different Catalogs attached to that Store, but never from another Store. This prevents a Store from grouping a Product that is not listed in that Store.

**Implementation boundary:** the physical schema, API, admin UI, storefront UI, and tests are deferred to a separate future work package after Stage 3B and an approved use-case brief. ProductGroup is not a `ProductVariant`, `ProductCollection`, sale Bundle/Kit, or order/inventory unit. Do not add ProductGroup tables during the first Model C migration. Keep ProductCollection as a separate merchandising concept.

The accepted ADR-019 D4 attribute ownership model remains binding: Catalog-level typed definitions/values for canonical Product/Variant facts, and Store-level definitions only for Store-listing merchandising values. Do not restore the old ambiguous nullable mixed-scope definition.

## 5. Decision 13 — authoritative reference reconciliation

Original Decision 13 points to three documents that were written before ADR-019 and still contain Store-as-tenant recommendations:

- `doc/05-data/Target-Data-Model-and-ERD.md`
- `doc/05-data/Commerce-Data-Model-Review-and-Decision-Register.md`
- `doc/02-architecture/Commerce-Reference-Architecture-Study.md`

Those documents contain useful historical implementation observations and commerce patterns, but their Store-as-commercial-tenant conclusions are **not current authority** after ADR-019. They must not be used as normative instructions for M1.

**Recommended source-of-truth hierarchy for the complete ADR-018 package:**

1. Accepted ADR-019 for amended Decisions 6–12.
2. ADR-018 itself for Decisions 1–5 and 13, only after full owner acceptance.
3. ADR-018 Target Domain Model as the proposed logical Model C definition, subject to the explicit clarifications in Section 4.
4. ADR-018 Implementation & Migration Roadmap as a proposed sequence, not migration authorization.
5. Older ERD, Data Model Review, and Commerce Reference Architecture Study as historical/supporting research only where they do not conflict with ADR-019 or the reconciled target model.

**Draft reconciliation recorded:** original ADR-018 Decision 13 now points to the reconciled Model C Target Domain Model, the Implementation & Migration Roadmap, and accepted ADR-019 for its amended clauses. The older ERD, Data Model Review, and Reference Architecture Study remain linked as historical/supporting research only where non-conflicting. Decision 13 itself remains Proposed pending full-package owner acceptance; the reference update does not authorize implementation.

## 6. Security, integrity, and operability assessment

The Model C direction is viable only if its ownership boundaries are enforced consistently across every access path.

| Area | Evidence-based risk | Required design / verification |
|---|---|---|
| Commercial tenant vs operational Store | The current Product Host is Store-scoped; Model C introduces a parent MerchantAccount and shared Catalogs. | Preserve `StoreId` on operational records. Enforce same-MerchantAccount ownership on Store/Catalog attachments with composite keys and FKs. Never permit cross-MerchantAccount catalog sharing. |
| Identity and membership | Current Identity is Store-associated; multiple tenant memberships are not implemented. | Perform an authorized read-only duplicate-email collision audit before globalizing identity. Never auto-merge identities. Introduce parent Account membership and child Store membership with revocation enforced by runtime authorization. |
| Resource authorization | A global role or a single `store_id` claim cannot express membership-specific permissions across multiple Stores. | Use resource-based authorization after resolving the requested resource and active tenant context; deny by default; test cross-account, cross-store, inactive and revoked memberships. |
| EF Core query filters | Global filters can add default LINQ predicates but can be disabled and do not automatically secure raw SQL or all write paths. | Treat filters as defense-in-depth only. Explicitly audit `IgnoreQueryFilters`, `FromSql`, `ExecuteSql`, `ExecuteUpdate`, `ExecuteDelete`, direct connections, workers, caches, exports, search and reporting. |
| Default Catalog | Filtered unique indexes can enforce “at most one”; they do not prove that every active Store has a default Catalog. | Provision/activate inside a transaction; test existence, replacement, concurrent transfer, rollback, and no cross-MerchantAccount default ownership. |
| Shared canonical Product | An edit to a Product in a shared Catalog can affect all attached Stores. | Keep publication, price, Store SKU, stock, and inventory Store-specific. Require explicit StoreListing attachment; attachment must not auto-publish. Define cache invalidation and audit semantics for shared edits. |
| Inventory/listing transitions | Existing inventory, cart, order, adjustment and stock-count records have different current-state vs historical-fact semantics. | Preserve ADR-019's sellable-identity protocol, parent StoreListing locking, logical StoreVariantOffer retirement, and historical references. Test competing writes and rollback atomically. |
| Migration/recovery | Stages 2 and 3B affect Identity, authorization, data ownership, and sellable identity. | Use additive expand-and-contract, restored database copies, row-count/key parity checks, explicit rollback points, repeatable migration tests, and no destructive cleanup without separate authorization. |

### 6.1 Default Catalog indexes are not an existence guarantee

The two approved filtered unique indexes are appropriate for their respective “at most one” constraints. SQL Server filtered indexes operate on a defined subset of rows; they do not guarantee the presence of a row for every parent entity. The target design correctly places the “exactly one for every active Store” requirement in transactional provisioning/activation logic and tests. Preserve that distinction.

### 6.2 Authorization is not replaced by query filters

Microsoft documents global query filters as automatic LINQ predicates and documents ways to disable them. ASP.NET Core resource-based authorization requires imperative authorization against the loaded resource; a declarative role/route check alone cannot determine every resource-specific permission. The design must keep endpoint authorization, membership/resource authorization, explicit Store scoping, database referential integrity, and defense-in-depth filters as separate controls.

## 7. Architecture references — patterns, not schemas to copy

The following official references support the review's design constraints:

- Microsoft Azure Architecture Center — [Tenancy models](https://learn.microsoft.com/en-us/azure/architecture/guide/multitenant/considerations/tenancy-models): define the tenant from the customer/business relationship; a B2B tenant commonly represents a customer organization with multiple users.
- Microsoft Azure Architecture Center — [Identity in multitenant solutions](https://learn.microsoft.com/en-us/azure/architecture/guide/multitenant/considerations/identity): separate identity from tenant authorization; support multi-tenant membership and tenant-specific permissions where required.
- Microsoft EF Core — [Global Query Filters](https://learn.microsoft.com/en-us/ef/core/querying/filters) and [Multitenancy](https://learn.microsoft.com/en-us/ef/core/miscellaneous/multitenancy): filter behavior, context tenant state, disabling filters, and the limits of query-filter-only isolation.
- ASP.NET Core 10 — [Resource-based authorization](https://learn.microsoft.com/en-us/aspnet/core/security/authorization/resource-based?view=aspnetcore-10.0): resource authorization after the resource is loaded.
- SQL Server — [Filtered indexes](https://learn.microsoft.com/en-us/sql/relational-databases/indexes/create-filtered-indexes): filtered unique index behavior and design constraints.
- Shopify — [ProductVariant](https://shopify.dev/docs/api/admin-graphql/latest/objects/productvariant): variant as the sellable option combination with inventory, price, SKU/barcode, and media associations.
- Shopify — [Combined Listings](https://shopify.dev/docs/apps/build/product-merchandising/combined-listings): a documented example of grouping distinct child Products under a shared product-detail presentation; note that Shopify restricts this feature to Shopify Plus and its model is not identical to RetailFlow's proposed Store-scoped ProductGroup.
- commercetools — [Product Selections](https://docs.commercetools.com/merchant-center/product-selections) and [Product Catalog Overview](https://docs.commercetools.com/commerce/product-catalog-overview): products are assigned to selections, and selections are assigned to Stores to determine each Store's assortment. This supports separating canonical Product ownership from Store availability.
- Medusa — [Product Module](https://docs.medusajs.com/resources/commerce-modules/product): product options/variants and organization structures such as categories and collections are separate concepts; use as a modularity reference, not as a schema to copy.
- Vendure — [Channels](https://docs.vendure.io/current/framework/core-concepts/channels): channel-scoped products, pricing, stock locations, assets, orders and customer context.
- Medusa — [Product module](https://docs.medusajs.com/resources/commerce-modules/product), [Sales Channel module](https://docs.medusajs.com/resources/commerce-modules/sales-channel), and [Inventory module](https://docs.medusajs.com/resources/commerce-modules/inventory): domain modules and distinct product, selling-channel and inventory responsibilities.

These sources validate architectural patterns; none is a mandate to copy another platform's schema. In particular, RetailFlow's Store-scoped ProductGroup is a proposed domain decision derived from the requirement that group membership must not expose products that the current Store does not list; it is not claimed to be an exact implementation of Shopify Combined Listings or commercetools Product Selections. RetailFlow must preserve its SQL Server constraints, existing identifiers, order snapshots, and migration history.

## 8. M0-OP4 closure criteria

M0-OP4 should remain open until all of the following are evidenced:

1. The complete ADR-018 text is reconciled with accepted ADR-019; no superseded Store-as-tenant / Option E wording remains presented as current authority.
2. The owner-approved clarifications to original ADR-018 Decisions 2 and 5 are reflected consistently in the original ADR, Target Domain Model, Roadmap, and governance records.
3. Original Decisions 1, 3, 4, and 13 receive final engineering review; Decision 13's normative references point to the current authority hierarchy.
4. The target model and migration roadmap agree on ownership, keys, constraints, transaction invariants, stages, and deferred capabilities, including StoreVerticalProfile and the explicitly deferred Store-scoped ProductGroup contract.
5. Current-source evidence is updated from the exact reviewed `main` SHA; old 48-table/41-DbSet counts are not reused as current facts.
6. A final independent review confirms no contradiction among ADRs, governance registers, target model, roadmap, security review, traceability matrix, and implementation baseline.
7. The Project Owner explicitly accepts the complete amended ADR-018 package and the governance record is updated with date and scope.

Passing these documentation and architecture criteria closes only the M0-OP4 decision package after owner approval. It does not itself approve M0 GO or authorize M1.

## 9. Proposed next work sequence

| Step | Work | Deliverable | Gate |
|---|---|---|---|
| 1 | Reconcile stale governance and architecture references to ADR-019 | Historical notices, corrected links, current-source baseline note | Review only |
| 2 | Incorporate the approved D2/D5 clarifications in ADR-018, Target Domain Model, Roadmap, and governance records | Consistent owner-approved architecture contract | **Completed in this PR; pending CI/review** |
| 3 | Final-review original Decisions 1, 3, 4, and 13 and reconcile all supporting references | No unresolved normative contradictions | M0-OP4 evidence |
| 4 | Independent consistency review across ADRs, target model, roadmap, security, and traceability | Review findings closed or explicitly dispositioned | M0-OP4 evidence |
| 5 | Submit the reconciled ADR-018 package for explicit Project Owner acceptance | Proposed ADR package + decision record | Owner approval |
| 6 | Evaluate M0 GO separately against all M0 operational and security evidence | Separate M0 GO decision record | Separate owner approval |
| 7 | Only after M0 GO, prepare an implementation-specific M1 brief and recovery/rollback plan | M1 implementation brief | Separate authorization |

**No schema migration, application-code change, duplicate-email data cleanup, production database inspection, or M1 implementation is included in this review.** Any read-only production database audit requires separately authorized access and a documented safe connection path.

---

## 10. Review sign-off

**Engineering recommendation:** `D2/D5 CLARIFICATIONS OWNER-APPROVED AND INCORPORATED IN THE DRAFT — FULL ADR-018 / M0-OP4 STILL OPEN`

**Still not approved by this document:**
- Full ADR-018 acceptance
- M0-OP4 closure
- M0 GO
- M1 planning or implementation
- Production readiness

**Prepared against:** `main` @ `f129f0b0fd90138ebac63e2f703b26cd486ec61d`  
**Review PR:** [#133](https://github.com/ayhm325/RetailFlow/pull/133) — Draft, not merged.
