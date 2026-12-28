# M0-OP4 — ADR-018 Post-ADR-019 Architecture Review

> **Historical snapshot — superseded in governance status on 2026-12-27 (`M0-OP4 = CLOSED`, `ADR-018 = ACCEPTED`) and aligned in Phase 1.4/1.4.1 and DB-05–DB-12 on 2026-12-28:** This review preserves its original `2026-12-24` text, date, and baselines (`f129f0b` / `3701477`). All contemporaneous `PROPOSED` / `PENDING_FORMAL_PACKAGE_ACCEPTANCE` statuses inside this file describe the state on `2026-12-24` only. Current authoritative status: **`ADR-018` Accepted (`2026-12-27`), `ADR-019` Accepted (`2026-12-24`; D3 unchanged), `M0-OP4 = CLOSED`, `M0 = HOLD`, `M1 = BLOCKED`, `PRODUCTION_READINESS = BLOCKED`**. Findings **`F-02`**, **`F-03`**, and **`F-04`** are now **`OWNER-RESOLVED — DESIGN APPROVED; IMPLEMENTATION VALIDATION PENDING`** under `DB-12` (`2026-12-28`). For the current target model and roadmap, see [ADR-018-Target-Domain-Model.md](./ADR-018-Target-Domain-Model.md) and [ADR-018-Implementation-and-Migration-Roadmap.md](./ADR-018-Implementation-and-Migration-Roadmap.md).

**Review status (historical, `2026-12-24`):** `ORIGINAL DECISIONS 1, 3, 4, AND 13 OWNER-APPROVED (2026-12-24); FINAL CROSS-DOCUMENT REVIEW AND FORMAL FULL-PACKAGE ACCEPTANCE PENDING`
**Decision status (historical, `2026-12-24`):** `ALL SURVIVING ORIGINAL ADR-018 DECISION CLAUSES OWNER-APPROVED (2026-12-24); ORIGINAL DECISIONS 6–12 GOVERNED BY ACCEPTED ADR-019; FORMAL FULL ADR-018 PACKAGE ACCEPTANCE PENDING`
**Review date:** 2026-12-24  
**Repository:** `ayhm325/RetailFlow`  
**Reviewed baseline:** `main` @ `f129f0b0fd90138ebac63e2f703b26cd486ec61d` *(historical review snapshot; revalidated `2026-12-26` against `main` @ `3701477e25f9d0f505e8caa7f61c7acc06350fb1` — see [M0-OP4-Final-Acceptance-Readiness.md](./M0-OP4-Final-Acceptance-Readiness.md))*
**PR #131:** merged at `56317c16bc585d0260285d23aa5dc281063a98ab`; its complete CI run `51561306211` passed.  
**PR #133:** merged at `6beb4e14a275d51669a0775b0187d13386fe36ce` (`2026-12-24T11:26:33Z`).
**Current-main CI (`3701477`):** `RetailFlow CI #1240` (`51829279965`) passed (**15/15 jobs**); `RetailFlow Security and Supply Chain #685` (`51829279958`) passed (3 success, 2 skipped PR-only checks); `CodeQL #526` (`51829279538`) passed. *(Historical `f129f0b`: Run `51564065631` was in progress when this review was originally recorded; Security run `51564065767` passed.)*
**Scope:** Governance, architecture, current-code and documentation reconciliation only. No production code, database schema, migration, environment, or operational configuration changed.

> This is an independent engineering recommendation for the Project Owner. It does **not** mark ADR-018 Accepted, close M0-OP4, authorize M0 GO, authorize M1, or establish Production Readiness.

> **Phase 1.4 & DB-05–DB-12 Alignment Note (`2026-12-28`):** Subsequent governance sign-off formally accepted `ADR-018` (`2026-12-27`, closing `M0-OP4` only; `M0 = HOLD`, `M1 = BLOCKED`, `PRODUCTION_READINESS = BLOCKED`), and on `2026-12-28` the Project Owner explicitly approved target database decisions **`DB-05` through `DB-12`** (including design-level resolutions for **`F-02`**, **`F-03`**, and **`F-04`**; implementation validation remains pending, **`ADR-019` D3 unchanged**). Authoritative current details live in [ADR-018-Owner-Decision-Proposal.md](./ADR-018-Owner-Decision-Proposal.md), [ADR-018-Target-Domain-Model.md](./ADR-018-Target-Domain-Model.md), and [Model-C-Database-Architecture-Design-Draft.md](../05-data/Model-C-Database-Architecture-Design-Draft.md). The body below is preserved as a **historical `2026-12-24` snapshot**. No accepted ADR clauses were altered and no implementation is authorized.

---

## 1. Executive conclusion

The accepted [ADR-019](../02-architecture/adr/ADR-019-ADR-018-Model-C-Amendment.md) is now the binding architecture authority for original ADR-018 Decisions 6–12. Its approved D1–D6 establish:

- `MerchantAccount 1:N Store` as the commercial ownership / tenant boundary, with Store retained as the independent operational commerce scope.
- Model C: MerchantAccount-owned Catalogs and canonical Products/Variants, attached to Stores through StoreCatalogs, StoreListings, and StoreVariantOffers.
- Membership-based identity and authorization, distinct from customer profiles.
- Store-specific prices, listings, inventory, and operational records.
- SalesChannel and StockLocation as distinct concepts, with implementation deferred to Stage 4.

This resolves the former ADR-record authority contradiction. The Project Owner approved the clarifications to original ADR-018 Decisions 2 and 5 and separately approved original Decisions 1, 3, 4, and 13 on 2026-12-24. The full ADR-018 document package remains Proposed pending final cross-document consistency review and separate formal package acceptance; M0-OP4 is not closed.

**Engineering recommendation:** retain Model C as the already owner-approved target for Decisions 6–12; do not reopen or silently weaken it. The D2 and D5 clarifications and original Decisions 1, 3, 4, and 13 are now owner-approved within their recorded scopes and must remain consistent across ADR-018, the Target Domain Model, the Roadmap, and governance records. Complete M0-OP4 through final cross-document consistency verification, latest-head CI evidence, and separate formal acceptance of the complete ADR-018 package. M0 GO and M1 are separate gates.

## 2. Authority and decision boundary

| Artifact / item | Current authority | Treatment in this review |
|---|---|---|
| ADR-019 | **Accepted** — partial amendment of ADR-018 Decisions 6–12 | Binding for its amended clauses. |
| ADR-018 | **Proposed** as a complete package | Original Decisions 1–5 and 13 have owner approval within their recorded scopes; original Decisions 6–12 are governed by accepted ADR-019. Formal package-level acceptance remains separate and pending. |
| ADR-018-F-01 | **Closed** | This is the ADR-record authority contradiction only. |
| M0-OP4 | **PENDING_FORMAL_PACKAGE_ACCEPTANCE** | All surviving decision clauses have owner approval; remains open until final independent consistency review and separate formal acceptance of the complete ADR-018 package. |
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

**Finding:** sound and consistent with the Project Owner's approved multi-vertical product direction. The shared commerce core should model stable commerce concepts once; a vertical is a business/product classification and an input to default experience, not a separate application, database, tenant, or sales channel.

**Recommendation:** retain, with these boundaries made explicit:

- Keep shared commerce invariants and lifecycle behavior vertical-neutral. Sector differences must not be scattered through endpoint branches, Store names/slugs, themes, or the existing Physical/OnlineOnly StoreType.
- Use typed, explicitly owned extension data for genuine sector-specific facts. Do not add a growing set of nullable sector columns to the universal Product contract, and do not use opaque JSON as the authoritative store for identifiers, money, inventory, order state, or other integrity-sensitive facts.
- Keep canonical product classification/attributes distinct from Store-owned merchandising Categories and storefront navigation. A Category is not automatically a Vertical, and a Vertical is not a SalesChannel.
- Avoid per-vertical database schemas, application forks, and automatic creation of a new Product model for every sector.

**Required clarification for full acceptance:** sector-specific behavior must have a named business owner, a bounded domain responsibility, explicit data ownership, versioned configuration/schema contracts where applicable, and tenant-aware authorization. This decision does not imply arbitrary merchant-supplied executable code or a public third-party extension marketplace.

**Evidence basis:** commercetools describes a central Product Catalog and separate Store assortments through Product Selections; Shopify's Standard Product Taxonomy connects product categories to category-specific attributes while preserving a structured product model. These are useful patterns, not schemas RetailFlow should copy.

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

**Finding:** the principle is sound, but the current wording conflates two different concepts and does not define the security or ownership boundary. The current Product Host does not yet implement a general capability registry or vertical module engine.

**Recommendation:** retain the principle, but define the terms and their relationship before full ADR acceptance:

- A **Capability** describes a feature that may be available or enabled at a defined business scope. A **Module** is a code/domain ownership boundary that implements domain behavior. They are related but are not necessarily one-to-one: one module may implement several capabilities, and one capability may cross stable module contracts.
- Keep these policy layers separate: platform availability; vertical-provided defaults; MerchantAccount/Store (and, only when introduced, SalesChannel) enablement or configuration; commercial entitlement if plans are later introduced; and the current user's authorization to perform a specific action.
- A vertical default is a recommendation/onboarding default. It must not silently grant a commercial entitlement, elevate a role, or authorize a user. Capability enablement is not authorization.
- The server must enforce capability state and resource authorization in Application/API paths. Hiding a button or route in React is presentation behavior and never a security boundary.
- Give each capability an explicit ownership scope and lifecycle. Do not assume every future capability is Store-scoped; some may belong to the Platform or MerchantAccount, while SalesChannel scope remains deferred with Stage 4.
- Prefer a **modular monolith** within the existing RetailFlow API/Application/Domain/Infrastructure deployment as the initial implementation shape: clear domain ownership, stable contracts, explicit dependencies, tests, and module-owned persistence. Do not introduce a runtime plugin loader, arbitrary merchant code, or independently deployed microservices solely to satisfy the word Module. Revisit distribution only when independent deployment, scaling, fault isolation, or team ownership justifies its operational cost.
- Version configuration contracts where persisted settings can evolve. Disabling a capability must stop new use through server-side policy without deleting historical commerce records or silently changing order/inventory facts.

**Required acceptance criteria:** identify the authority that enables each capability; verify disabled capabilities are rejected server-side; prove a capability cannot be used across another MerchantAccount/Store; separate feature enablement from membership/role checks; validate dependency/version incompatibilities; and preserve data on disablement. Do not create generic Capability tables or a generic plugin platform until concrete capability use cases and scope ownership justify them.

### 4.4 Decision 4 — optional Electronics starter taxonomy

**Finding:** the optional/blank-by-default direction matches the current code, but the phrase Electronics starter taxonomy needs a precise implementation boundary.

**Current-source evidence (main @ f129f0b0fd90138ebac63e2f703b26cd486ec61d):**

- PlatformStoreService.CreateStoreAsync does not invoke ElectronicsCatalogDefaults.AddMissing; the integration test creates a Store and verifies it starts with zero Categories, Brands, and Products.
- ElectronicsCatalogDefaults.AddMissing currently creates Store-owned Categories and Brands only. It does not create a canonical Catalog, canonical taxonomy, Products, a CommerceVertical, or a general-purpose vertical template engine.
- CategoryConfiguration and BrandConfiguration define unique (StoreId, Slug) indexes. These protect database uniqueness for each Store.
- ElectronicsCatalogDefaultsTests verifies blank Store creation, an explicit seed invocation, a second sequential invocation creating zero additional rows, and preservation of a customized category on that second invocation.

**Evidence limitations discovered in the source review:**

- The test does not cover a partially populated Store containing merchant-customized rows with matching starter slugs before the first seed invocation.
- The test does not exercise two concurrent calls for the same Store.
- The helper performs read-then-add operations. The unique indexes prevent duplicate persisted slugs, but a concurrent competing invocation can still lose the insert race and fail with a uniqueness exception; the indexes do not make both calls complete successfully or provide an idempotent retry protocol.

**Recommendation:** retain Decision 4 as an optional, explicitly provisioned starter merchandising taxonomy, subject to the following contract:

1. New Stores remain blank by default; no automatic Electronics inference from Store name, slug, StoreType, products, or tenant identity.
2. The current helper's scope is described accurately as Store Categories and Brands, not a canonical Catalog or global taxonomy.
3. Repeated sequential provisioning is idempotent and additive-only. Existing merchant-managed fields and hierarchy are never overwritten.
4. Before provisioning is exposed to concurrent/retriable requests, serialize the operation per Store or implement a bounded unique-conflict re-read/reconciliation strategy. Add a concurrency integration test proving no duplicates and a well-defined successful outcome.
5. Add a first-run partial-customization test and require the latest PR CI integration suite to pass before recording implementation verification as complete.

This finding does not require changing production code in this documentation PR. It distinguishes a sound optional-template decision from the narrower guarantees currently demonstrated by the helper and its test.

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

Original Decision 13 previously pointed to three documents written before ADR-019. Their Store-as-commercial-tenant conclusions conflict with the accepted Model C amendment and are not current architecture authority:

- doc/05-data/Target-Data-Model-and-ERD.md
- doc/05-data/Commerce-Data-Model-Review-and-Decision-Register.md
- doc/02-architecture/Commerce-Reference-Architecture-Study.md

They remain useful for historical implementation observations and non-conflicting commerce patterns, but must not be used as normative M1 instructions.

**Recommended authority and evidence hierarchy:**

1. **Accepted decision authority:** accepted ADR-019 is binding for original ADR-018 Decisions 6–12 that it explicitly amends. The explicit owner-approved clarifications to original Decisions 2 and 5 are binding within their stated scope and are recorded in the Owner Decision Proposal; they do not constitute acceptance of the complete ADR-018 package.
2. **Unamended ADR decisions:** original ADR-018 Decisions 1, 3, 4, and 13 received explicit owner approval on 2026-12-24 within the scope recorded in the Owner Decision Proposal; this is distinct from formal acceptance of the complete reconciled document package.
3. **Target design:** ADR-018 Target Domain Model is the proposed logical Model C structure. It is subordinate to accepted ADR decisions and is not a physical schema or migration specification by itself.
4. **Migration planning:** ADR-018 Implementation & Migration Roadmap describes a proposed sequence and verification conditions only. It is not permission to create migrations, alter a database, or start M1.
5. **Implemented application behavior:** the exact Git commit's source code, EF Core configurations, migrations, and tests establish what is implemented in the repository. Documentation and ADRs cannot override observed code.
6. **Deployed database behavior:** an authorized, timestamped, read-only inspection of the target database establishes live schema/data state. A DbContext declaration or EF model snapshot does not prove that a live database has the same schema or migration state.
7. **Historical/supporting research:** the older ERD, Data Model Review, and Commerce Reference Architecture Study remain supporting references only where they do not conflict with accepted ADR-019 or the reconciled Model C target.

**Conflict rule:** use accepted ADRs to determine the approved target direction; use the exact source/migration baseline to describe repository implementation; use authorized database evidence to describe a live environment. Never use one of those evidence classes as a substitute for another.

**Draft reconciliation recorded:** original ADR-018 Decision 13 now points to the Target Domain Model, the Implementation & Migration Roadmap, and accepted ADR-019 while preserving the historical/supporting status of older references. The Project Owner approved Decision 13 on 2026-12-24; formal acceptance of the complete ADR-018 document package remains pending.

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
- Microsoft .NET Architecture — [Common web application architectures](https://learn.microsoft.com/en-us/dotnet/architecture/modern-web-apps-azure/common-web-application-architectures): explains logical separation into layers within a single deployed application and the maintainability/deployment tradeoffs; this supports evaluating a modular monolith before introducing independently deployed services.
- Shopify — [Standard Product Taxonomy](https://help.shopify.com/en/manual/products/details/product-category): product categories can provide category-specific attributes and downstream channel/classification behavior; use as evidence that product classification/taxonomy is distinct from a Store's onboarding Vertical and Store-owned merchandising Category.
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

## 8. M0-OP4 closure criteria *(Historical snapshot as of `2026-12-24` — superseded by `2026-12-27` formal acceptance; `M0-OP4 = CLOSED`)*

M0-OP4 should remain open until all of the following are evidenced:

1. The complete ADR-018 text is reconciled with accepted ADR-019; no superseded Store-as-tenant / Option E wording remains presented as current authority.
2. The owner-approved clarifications to original ADR-018 Decisions 2 and 5 are reflected consistently in the original ADR, Target Domain Model, Roadmap, and governance records.
3. Original Decisions 1, 3, 4, and 13 completed engineering review and received explicit Project Owner approval on 2026-12-24; their approved scope and conditions are recorded in the Owner Decision Proposal. Decision 4's concurrent-provisioning condition remains a future acceptance condition before exposing that operation to concurrent/retriable callers.
4. The target model and migration roadmap agree on ownership, keys, constraints, transaction invariants, stages, and deferred capabilities, including StoreVerticalProfile and the explicitly deferred Store-scoped ProductGroup contract.
5. Current-source evidence is updated from the exact reviewed `main` SHA; old 48-table/41-DbSet counts are not reused as current facts.
6. A final independent review confirms no contradiction among ADRs, governance registers, target model, roadmap, security review, traceability matrix, and implementation baseline; it also verifies the latest PR CI result and closes or explicitly dispositions the Electronics starter's partial-customization/concurrency test gaps.
7. The Project Owner separately accepts the complete amended ADR-018 document package after the final consistency review; the four decision approvals already recorded must not be treated as this package-level sign-off.

Passing these documentation and architecture criteria closes only the M0-OP4 decision package after owner approval. It does not itself approve M0 GO or authorize M1.

## 9. Proposed next work sequence *(Historical snapshot as of `2026-12-24` — Step 5 completed `2026-12-27`; `M0 = HOLD`, `M1 = BLOCKED`)*

| Step | Work | Deliverable | Gate |
|---|---|---|---|
| 1 | Reconcile stale governance and architecture references to ADR-019 | Historical notices, corrected links, current-source baseline note | Review only |
| 2 | Incorporate the approved D2/D5 clarifications in ADR-018, Target Domain Model, Roadmap, and governance records | Consistent owner-approved architecture contract | **Completed in this PR; pending CI/review** |
| 3 | Record the independent engineering review and owner decisions for original Decisions 1, 3, 4, and 13 | Recommendations approved with stated boundaries | Completed; Owner-approved 2026-12-24 |
| 4 | Complete final consistency review across ADRs, target model, roadmap, security, governance matrix, and traceability; verify latest PR CI and disposition the partial-customization/concurrency test gaps | Review findings closed or explicitly dispositioned | M0-OP4 evidence; pending latest-head CI |
| 5 | Submit the reconciled ADR-018 package for explicit Project Owner acceptance | Proposed ADR package + decision record | Owner approval |
| 6 | Evaluate M0 GO separately against all M0 operational and security evidence | Separate M0 GO decision record | Separate owner approval |
| 7 | Only after M0 GO, prepare an implementation-specific M1 brief and recovery/rollback plan | M1 implementation brief | Separate authorization |

**No schema migration, application-code change, duplicate-email data cleanup, production database inspection, or M1 implementation is included in this review.** Any read-only production database audit requires separately authorized access and a documented safe connection path.

---

## 10. Review sign-off *(Historical snapshot as of `2026-12-24` — superseded in `ADR-018` acceptance & `M0-OP4` closure on `2026-12-27`; `M0 = HOLD`, `M1 = BLOCKED`, `PRODUCTION_READINESS = BLOCKED`)*

**Engineering recommendation:** `ORIGINAL ADR-018 DECISIONS 1–5 AND 13 OWNER-APPROVED WITH RECORDED SCOPES; DECISIONS 6–12 GOVERNED BY ACCEPTED ADR-019 — FORMAL FULL-PACKAGE ACCEPTANCE AND M0-OP4 CLOSURE STILL OPEN`

**Still not approved by this document:**
- Full ADR-018 acceptance
- M0-OP4 closure
- M0 GO
- M1 planning or implementation
- Production readiness

**Prepared against:** `main` @ `f129f0b0fd90138ebac63e2f703b26cd486ec61d` *(revalidated `2026-12-26` at `3701477e25f9d0f505e8caa7f61c7acc06350fb1` in [M0-OP4-Final-Acceptance-Readiness.md](./M0-OP4-Final-Acceptance-Readiness.md))*
**Review PR:** [#133](https://github.com/ayhm325/RetailFlow/pull/133) — **Merged** (`6beb4e14a275d51669a0775b0187d13386fe36ce`, `2026-12-24T11:26:33Z`).
