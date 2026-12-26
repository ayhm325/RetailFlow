# ADR-019: Model C Multi-Tenant, Catalog, Pricing, and Membership Amendment (Amends ADR-018)

**Status:** **Accepted — Project Owner Approved (`2026-12-24`)** *(partial amendment of `ADR-018` Decisions 6–12; `ADR-018` Decisions 1–5 and 13 remain unaffected)*  
**Date:** `2026-12-24`  
**Owner / Approver:** Project Owner  
**Amends:** [ADR-018: Multi-Vertical Commerce Core and Catalog Architecture](./ADR-018-Multi-Vertical-Commerce-Core-and-Catalog.md) *(Decisions `6–12` only; Decisions `1–5` and `13` remain unaffected)*  
**Precedent:** Follows the partial-amendment pattern established by [ADR-015](./ADR-015-Same-Origin-SPA-Custom-Header-CSRF-Amendment.md) (`Amends ADR-007`) and `.agents/rules/02-architecture-and-adr.md` (`A new ADR supersedes an old one by reference; retain both`).

---

## 1. Context & Relationship to Original ADR-018

Original [ADR-018](./ADR-018-Multi-Vertical-Commerce-Core-and-Catalog.md) (`2026-12-22`, `Proposed`) established the multi-vertical, vertical-neutral commerce direction for RetailFlow. Following independent architecture research, two read-only source audits (`b8a091b` baseline: EF Core `10.0.16`, `48` EF tables, `76` FKs, `44` true composite FKs, `22` Product/Variant/Option FKs, `2` `ProductSkuRegistry` triggers, `49` migrations), and iterative governance reviews, the Project Owner explicitly approved six foundational decisions **`D1–D6` on `2026-12-23`**.

This Amendment ADR exists to formally align the ADR record with those approved `D1–D6` decisions **without rewriting original `ADR-018`**, and is intended to resolve the authoritative-record contradiction identified as **`F-01`** upon formal acceptance of this Amendment ADR.

## 2. Problem Statement & Motivation

Independent review identified that original `ADR-018` Decisions `6–12` (lines `37–43`) contradict the owner-approved `D1–D6` Model C target architecture. Because repository governance (`doc/02-architecture/adr/README.md`, line `5`) states that *"each ADR's status inside its own file is the binding reference"*, a governance addendum alone cannot supersede ADR clauses. A dedicated Amendment ADR is therefore required.

## 3. Owner Authorization & Decision History

- **`2026-12-22`:** Original `ADR-018` authored (`Proposed`).
- **`2026-12-23`:** Project Owner explicitly approved individual decisions **`D1–D6`** (`OWNER_APPROVED_VIA_EXPLICIT_CONVERSATION`).
- **`2026-12-24`:** Project Owner authorized **Option 2 (Dedicated Amendment ADR)** to draft `ADR-019` (`Proposed`).
- **`2026-12-24`:** Project Owner formally accepted **`ADR-019`** as a partial amendment of `ADR-018` Decisions `6–12` and authorized closure of the ADR-record authority contradiction (`ADR-018-F-01`).
- **Not authorized by this acceptance:** Acceptance of the complete `ADR-018` package, closure of `M0-OP4`, `M0 GO`, `M1` implementation, or `PRODUCTION_READINESS`.

## 4. Clause-by-Clause Amendment Table (Original `ADR-018`, Decisions `6–12`)

| Original Clause (`ADR-018`) | Original Position (Exact Summary) | Approved Owner Decision(s) | Approved Replacement Rule | Treatment |
|---|---|---|---|---|
| **Decision 6** *(line 37)* | Platform-level attribute templates separate from Store-owned `StoreAttributeDefinition`; every Product/Variant attribute value references a Store-scoped definition. | **`D3`, `D4`** | Retain global `PlatformAttributeTemplate`, but split active definitions into **`CatalogAttributeDefinition`** (canonical `ProductAttributeValue`/`VariantAttributeValue`) and **`StoreAttributeDefinition`** (strictly for Store-only `StoreListingAttributeValue`). Reject nullable mixed-scope ownership. | **Superseded** *(partial — template separation retained)* |
| **Decision 7** *(line 38)* | `Product.CategoryId` remains the required primary category; secondary mappings additive. | **`D3`, `D4`** | Decouple canonical `Product` from any single Store's `Category`. Separate canonical **Product Taxonomy** *(external provider deferred)* from Store-owned merchandising **`Category`** linked via **`StoreListingCategory`** (composite FK prevents cross-Store category links). | **Superseded** |
| **Decision 8** *(line 39)* | Product variants remain optional; simple Products remain simple; no synthetic default Variant migration required. | **`D3`** | **`Product`** remains the canonical `Catalog`-owned product entity, and **`ProductVariant`** remains the optional canonical variant entity. Simple Products remain simple with **no synthetic default `ProductVariant`**. **`StoreListing`** represents a `Store`-specific selling/listing identity for a `Product`, and **`StoreVariantOffer`** represents a `Store`-specific selling offer referencing a `ProductVariant`. The `Store`-specific selling layer does **not** replace or rename the canonical `Catalog` entities. | **Retained / Adapted** |
| **Decision 9** *(line 40)* | A Variant must be able to own SKU/identifier, price and compare-at price, stock identity, variant-specific attributes, and variant media associations; explicit compare-at inheritance (`inherit, override, or none`). | **`D3`, `D4`** | All underlying Variant capabilities remain supported with explicit Model C ownership: **selling prices** are Store-specific (`StoreListing.Price` simple / `StoreVariantOffer.Price` variant override; never on canonical `Product`/`ProductVariant`); **compare-at inheritance** is `CompareAtPriceMode = InheritListing | Override | None` (`InheritListing` inherits `StoreListing.CompareAtPrice`, `NULL` if absent); **canonical identifiers** are `GTIN` (`GTIN-8`/`12`/`13`/`14`), `MPN`, and `Catalog SKU`; **`Store SKU`** is Store-specific across `StoreListings` and `StoreVariantOffers` within the Store uniqueness scope; **variant attributes** use `CatalogAttributeDefinition` and `VariantAttributeValue` *(see Decision 6)*; **variant media** uses `ProductVariantMedia` linked to `MerchantAccount`-owned `MediaAsset` *(see Decision 10)*; **stock identity** uses Option A `InventoryItem.StoreListingId` and nullable `InventoryItem.StoreVariantOfferId` *(see Decision 12)*. | **Partially Superseded / Adapted** *(ownership & inheritance semantics replaced; underlying Variant capabilities retained)* |
| **Decision 10** *(line 41)* | Store-owned catalog entities remain Store-scoped; cross-store FKs invalid. | **`D3`** | Canonical **`Product`/`ProductVariant`** belong to `MerchantAccount`-owned **`Catalog`**. **`Brand`** & **`MediaAsset`** are `MerchantAccount`-owned. Store-specific **`StoreListing`/`StoreVariantOffer`/merchandising** remain `Store`-scoped. **Ownership boundaries:** (1) cross-`MerchantAccount` ownership references remain prohibited; (2) cross-`Store` operational and `Store`-owned resource references remain prohibited; (3) shared canonical `Product`/`ProductVariant` references across `Stores` are permitted **only** through an explicitly attached `Catalog` owned by the same `MerchantAccount`; (4) each `StoreListing` remains `Store`-specific and must reference a valid `StoreCatalog` attachment; (5) this does **not** permit sharing `Store`-specific inventory, prices, customers, orders, or operational records. | **Superseded** *(canonical ownership moved to `Catalog`/`MerchantAccount`)* |
| **Decision 11** *(line 42)* | `Store` remains the current tenant/isolation boundary; defer `MerchantAccount`/Organization and `StoreMembership`; keep `StoreId` on operational data. | **`D1`, `D2`, `D5`** | **`MerchantAccount 1:N Store`** is the top-level commercial ownership and tenant boundary (no M:N `MerchantAccountStores`). **`Store`** remains the independent operational commerce scope (`StoreId` retained on operational tables). Target identity is **`AppUser → MerchantAccountMembership → StoreMembership`** with separate **`StoreCustomerProfile`**. | **Superseded** *(keeping `StoreId` on operational tables retained)* |
| **Decision 12** *(line 43)* | Keep `ProductId` required on `InventoryItem`; `VariantId NULL` = simple-product stock; multi-location inventory deferred. | **`D3`, `D6`** | Option A: **`InventoryItem`** requires **`StoreListingId`** + nullable **`StoreVariantOfferId`** *(plus filtered unique indexes and `UPDLOCK, HOLDLOCK` concurrency protocol)*. SQL FKs do **not** prove a `NULL` offer listing has zero variant offers (app/domain-enforced). Multi-location (`StockLocation`) remains deferred to Stage 4. | **Superseded** *(multi-location deferral retained)* |

*Original `ADR-018` Decisions `1–5` (lines `29–36`) and Decision `13` (line `44`) are **unaffected** by this Amendment.*

## 5. Summary of Approved Owner Decisions to Be Incorporated Upon Acceptance (`D1–D6`, `2026-12-23`)

- **`D1` (`APPROVED`):** `MerchantAccount 1:N Store`; top-level commercial ownership and tenant boundary.
- **`D2` (`APPROVED`):** Independent `Store` operational scope (`Orders`, `OrderItems`, `Customers`, `Inventory`, `InventoryAdjustments`, `StockCount`, `Returns`, `Fulfillment`, `COD`/finance, `StoreSettings`). No implicit cross-Store sharing.
- **`D3` (`APPROVED`):** Model C (`Platform → MerchantAccount → Catalog(s) → Product / ProductVariant`; `MerchantAccount → Store → StoreCatalog → StoreListing → StoreVariantOffer`). **Every active `Store` has exactly one Default `Catalog`** (`StoreCatalogs.IsDefault bit NOT NULL DEFAULT (0)`), and **a `Catalog` may be Default for at most one `Store` within its `MerchantAccount`**. Both SQL Server filtered unique indexes are required:
  - `UX_StoreCatalogs_StoreId_IsDefault` on `(StoreId) WHERE IsDefault = 1` *(at most one default per `Store`)*.
  - `UX_StoreCatalogs_MerchantAccountId_CatalogId_IsDefault` on `(MerchantAccountId, CatalogId) WHERE IsDefault = 1` *(at most one `Store` designates a given `Catalog` as Default within its `MerchantAccount`; additional same-`MerchantAccount` attachments must be non-default)*.
  - *Limitation:* Neither index alone guarantees existence of a default; provisioning/activation transactions must guarantee it, and cross-`Store` default transfer locks both `Stores` rows in deterministic `Id` order with clean rollback on failure. Cross-`MerchantAccount` sharing is prohibited; attachment never auto-publishes; editing shared canonical `Product` affects all attached `Stores` without altering Store-specific prices/inventory/publication.
- **`D4` (`APPROVED`):** Distinct `GTIN` (`GTIN-8`, `GTIN-12`/UPC, `GTIN-13`/EAN/JAN, `GTIN-14` — optional, GS1 validation; RetailFlow is not a GS1 allocator), `MPN` (`Brand` ≠ `Manufacturer`), `Catalog SKU`, and `Store SKU`; Product Taxonomy vs Store `Category`; typed attributes; Store-specific pricing (`CompareAtPriceMode = InheritListing | Override | None`).
- **`D5` (`APPROVED`):** `AppUser → MerchantAccountMembership → StoreMembership`; scoped roles (`Owner`, `Admin` ≠ unlimited `Owner`, `Store Manager`, `Store Staff`, `PlatformAdmin`); parent revocation enforced at runtime/auth *(not by SQL FK alone)*; separate `StoreCustomerProfile` (`AppUserId` optional for guests); resource-based auth, least privilege, deny by default; never auto-merge duplicate emails.
- **`D6` (`APPROVED — Deferred to Stage 4`):** `SalesChannel` & `StockLocation` conceptually independent, initially `1:N` per `Store`, explicit channel-to-location availability, cross-Store shared inventory deferred. **`Region / Market`** remains a deferred Store-scoped commercial capability *(NOT a Tenant, NOT an expansion of `D1–D6`)*.

## 6. Authoritative Architecture References

- [ADR-018-Target-Domain-Model.md](../../00-governance/ADR-018-Target-Domain-Model.md) *(authoritative ERD, PK/AK & FK inventories, concurrency protocol, 12 default-Catalog tests)*
- [ADR-018-Implementation-and-Migration-Roadmap.md](../../00-governance/ADR-018-Implementation-and-Migration-Roadmap.md) *(Stages 1, 2, 3A, 3B, 4)*
- [ADR-018-Final-Review-Addendum.md](../../00-governance/ADR-018-Final-Review-Addendum.md) *(evidence baseline & 48-table matrix)*
- [ADR-018-Owner-Decision-Proposal.md](../../00-governance/ADR-018-Owner-Decision-Proposal.md) *(authoritative `D1–D6` register)*

## 7. Consequences, Security & Migration Impacts

- **Positive:** Intended to resolve **`F-01`** upon formal acceptance of this Amendment ADR without rewriting history; enables multi-store merchants, optional same-`MerchantAccount` Catalog sharing, and strict relational/tenant isolation.
- **Costs / Risks:** **Stage 2 (`Identity`/`Auth`/`Membership`/`Tenant Isolation`) is `MEDIUM–HIGH / TIER 3`**; **Stage 3B (`22` Product/Variant/Option composite FKs + `2` `ProductSkuRegistry` triggers + `OrderItem` Combined A+B + `InventoryItem` Option A + `Brands` `5a–5i`) is `HIGH` risk** requiring expand-and-contract, parity checks, and rollback evidence.
- **Security & Data Integrity:** Composite FKs enforce same-`MerchantAccount`/`Store` ownership; Global Query Filters & `SaveChanges` are defense-in-depth only; `StoreVariantOffer` retirement is logical (`RESTRICT` FKs preserved); completed `InventoryAdjustments` are corrected via compensating adjustment (DB immutability not claimed without verified trigger/constraint); `OrderItem` `private set` does not guarantee DB immutability.

## 8. Explicitly Deferred Implementation Decisions

- Live `AspNetUsers` duplicate-email collision count (`UNKNOWN` until authorized read-only DB audit).
- `D4` brief follow-ups: cross-entity `Catalog SKU` & `Store SKU` uniqueness (`ProductSkuRegistry` replacement), `Manufacturer` identity/`MPN` scope, external taxonomy provider, and cross-Catalog `GTIN` coexistence without auto-merge.
- Stage 3B discovery: `CustomerReturnItems.RestockedVariantId`, `ProductOptions`/`Values`, `ProductImages → MediaAssets`.
- **Open Medium-Severity Architecture Review Findings (`F-02`–`F-04` — preserved, not closed or downgraded):**
  - **`F-02` (Medium):** `Product.CatalogId` immutability / `StoreListings` alternate-key dependency; resolve before Stage 3B.
  - **`F-03` (Medium):** Draft Store pre-activation Default Catalog behavior; resolve before Stage 3A.
  - **`F-04` (Medium):** Historical `OrderItems` integrity and `Product.CatalogId` dependency; resolve before Stage 3B.
- Stage 4: `SalesChannel`, `StockLocation`, `Region / Market`, multi-warehouse, billing.

## 9. Alternatives Considered

1. **Leave original `ADR-018` unamended and rely on a governance addendum:** Rejected — violates `.agents/rules/02-architecture-and-adr.md:11` and `README.md:5`.
2. **Rewrite original `ADR-018` in place:** Rejected — destroys historical decision traceability.
3. **Full replacement ADR (`ADR-019` replacing all of `ADR-018`):** Deferred — owner selected Option 2 (Amendment ADR preserving unaffected Decisions `1–5` and `13`).

## 10. Official Technical References

- Microsoft Learn: [EF Core 10 Foreign & Principal Keys](https://learn.microsoft.com/en-us/ef/core/modeling/relationships/foreign-and-principal-keys?view=efcore-10.0), [Alternate Keys](https://learn.microsoft.com/en-us/ef/core/modeling/keys?view=efcore-10.0), [Global Query Filters](https://learn.microsoft.com/en-us/ef/core/querying/filters?tabs=ef10), [ExecuteUpdate & ExecuteDelete](https://learn.microsoft.com/en-us/ef/core/saving/execute-insert-update-delete?view=efcore-10.0), [ASP.NET Core 10 Resource-Based Auth](https://learn.microsoft.com/en-us/aspnet/core/mvc/security/authorization/resource-based?view=aspnetcore-10.0), [SQL Server Filtered Indexes](https://learn.microsoft.com/en-us/sql/relational-databases/indexes/create-filtered-indexes?view=sql-server-ver17), [Foreign Keys](https://learn.microsoft.com/en-us/sql/relational-databases/tables/create-foreign-key-relationships?view=sql-server-ver17), [Unique & Check Constraints](https://learn.microsoft.com/en-us/sql/relational-databases/tables/unique-constraints-and-check-constraints?view=sql-server-ver17).
- OWASP: [Multi-Tenant Security](https://cheatsheetseries.owasp.org/cheatsheets/Multi_Tenant_Security_Cheat_Sheet.html), [Authorization](https://cheatsheetseries.owasp.org/cheatsheets/Authorization_Cheat_Sheet.html).
- GS1: [GTIN Management Standard](https://www.gs1.org/standards/id-keys/gtin), [GTIN vs EAN vs UPC](https://support.gs1.org/support/solutions/articles/43000734124-what-is-the-difference-between-a-gs1-gtin-a-barcode-ean-and-a-upc-).

## 11. Acceptance & Supersession Conditions

- **Current Status:** **`Accepted`** — formally approved by the Project Owner on **`2026-12-24`**. This Amendment is authoritative for the partial amendment defined in Section 4.
- **Supersession scope:** The replacement rules in Section 4 supersede the conflicting original `ADR-018` Decisions `6–12` only. Original Decisions `1–5` and `13` remain unchanged and are not accepted or rejected by this Amendment.
- **`ADR-018-F-01` — CLOSED (`2026-12-24`):** The authoritative-record contradiction between original `ADR-018` Decisions `6–12` and owner-approved `D1–D6` is resolved by this formally accepted Amendment. This closure is specific to the ADR-018 architecture/governance finding. It does **not** close or alter the separate `F-01` in `doc/00-governance/M0-Risk-Register.md` (unsafe destination DB cleanup).
- **This acceptance does NOT:** accept the complete original `ADR-018` package, close `M0-OP4`, authorize migrations or application/database implementation, approve `M0 GO`, authorize `M1`, or establish `PRODUCTION_READINESS`.
- **Governance states (unchanged):** `D1–D6 = APPROVED (2026-12-23)` | `ADR-018 = PROPOSED` *(original record; full-package acceptance pending)* | `ADR-019 = ACCEPTED (2026-12-24; partial amendment)` | `ADR-018-F-01 = CLOSED` | `M0-OP4 = PENDING_FORMAL_PACKAGE_ACCEPTANCE` | `M0 = HOLD` | `M1 = BLOCKED` | `PRODUCTION_READINESS = BLOCKED` | `M0-OP3 = OWNER_APPROVED_LOCAL_ONLY`.
