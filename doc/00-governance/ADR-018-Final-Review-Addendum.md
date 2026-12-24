# ADR-018 — Final Architecture Closure & Review Addendum

**Status:** **`PROPOSED — D1–D6 OWNER-APPROVED (2026-12-23); FULL ADR ACCEPTANCE PENDING`**  
**Date:** `2026-12-23`  
**Governance Repo:** `ops/m0-3-live-sql-m0-4-readiness` @ `e0560b89889e8afe210e5d8f1dd7a8a97ce72de4` *(`main` @ `5be445d`)*  
**Application Repo — Verified Baselines (Read-Only):**
- **Backend/schema evidence baseline:** `b8a091b` *(EF Core `10.0.16`, `48` EF tables, `76` FKs, **`44` true composite FKs**, `22` Product/Variant/Option FKs, `2` `ProductSkuRegistry` triggers, `49` migrations)*
- **Actual current HEAD (verified `2026-12-23`):** `b81bc4b90ccfffa592ed54847642d51afb18c06a` on branch **`feat/platform-audit-log...origin/main`**
- **Actual current working-tree state:** **DIRTY** *(active user-owned work in progress adding `PlatformAuditLogs`: 7 modified files + 8 untracked files including `20261223195940_AddPlatformAuditLogs.cs` — completely untouched by this review; prior claim of a "clean working tree" at `b81bc4b` is corrected here)*

> **Authoritative references:** Structure & PK/AK/FK inventories live in [ADR-018-Target-Domain-Model.md](./ADR-018-Target-Domain-Model.md). Migration sequencing lives in [ADR-018-Implementation-and-Migration-Roadmap.md](./ADR-018-Implementation-and-Migration-Roadmap.md). Original [ADR-018-Multi-Vertical-Commerce-Core-and-Catalog.md](../02-architecture/adr/ADR-018-Multi-Vertical-Commerce-Core-and-Catalog.md) is **not overwritten** and remains `Proposed` as a complete package; its Decisions `6–12` are partially superseded by [accepted ADR-019](../02-architecture/adr/ADR-019-ADR-018-Model-C-Amendment.md) (`2026-12-24`), which closes `ADR-018-F-01` only.

> **Current-source reconciliation notice (2026-12-24):** The 48-table / 41-DbSet / 49-migration figures and the application HEAD/working-tree notes in this addendum describe its historical evidence baseline; they are not current-main counts. The reviewed current `main` snapshot is `f129f0b0fd90138ebac63e2f703b26cd486ec61d`, with 42 DbSet declarations and 49 model-snapshot `ToTable` mappings, including the later `PlatformAuditLogs` table. The exact current migration inventory, FK inventory, live database state, and production migration state require separate repeatable verification. See [Post-ADR-019 M0-OP4 Review](./ADR-018-Post-ADR019-Architecture-Review.md).

> **Current-source reconciliation notice (2026-12-24):** The 48-table / 41-DbSet / 49-migration figures and the application HEAD/working-tree notes in this addendum describe its historical evidence baseline; they are not current-main counts. The reviewed current `main` snapshot is `f129f0b0fd90138ebac63e2f703b26cd486ec61d`, with 42 DbSet declarations and 49 model-snapshot `ToTable` mappings, including the later `PlatformAuditLogs` table. The exact current migration inventory, FK inventory, live database state, and production migration state require separate repeatable verification. See [Post-ADR-019 M0-OP4 Review](./ADR-018-Post-ADR019-Architecture-Review.md).

---

## 1. Evidence Summary (`b8a091b` Historical Verified Baseline)

- **`48` EF Core tables** *(live M0.4 reported `50` user tables = `48` EF + `__EFMigrationsHistory` + `sysdiagrams`)*.
- **`37` tables with `StoreId`:** `34` `NOT NULL`, `3` `NULLABLE` (`AspNetUsers`, `EmailOutboxMessages`, `SessionTickets`); **`11` tables without `StoreId`**.
- **`76` FKs**, **`44` true composite FKs** *(reconciled with M0.4; earlier regex artifact reporting `45` wrongly counted 1:1 single-column `FK_StoreSettings_Stores_StoreId`)*.
- **`22` Product / ProductVariant / ProductOption composite FKs** (all `Restrict` except `ProductSkuRegistry` `Cascade`).
- **`2` SQL triggers:** `TR_Products_ProductSkuRegistry`, `TR_ProductVariants_ProductSkuRegistry` (`UseSqlOutputClause(false)`).
- **`0` `HasQueryFilter` usages**; **`0` `AddDbContextPool` / `IDbContextFactory` / `AddPooledDbContextFactory`**.
- **`AppRole`:** `Customer = 1`, `MerchantOwner = 2`, `PlatformAdmin = 3`; `CK_MerchantInvitations_Role` locked to `[Role] = 2`.
- **`OrderItem`:** `private set` snapshots (`ProductName`, `Sku`, `VariantSummary`, `UnitPrice`, `LineTotal`) — **no SQL immutability trigger exists today**.
- **Duplicate-email collisions in live `AspNetUsers`:** **`UNKNOWN`** *(requires authorized read-only DB audit; never claim zero without evidence)*.

---

## 2. Owner-Approved Decisions (`2026-12-23`) & Architecture Corrections Closed

- **Owner-approved decisions (`OWNER_APPROVED_VIA_EXPLICIT_CONVERSATION`, `2026-12-23`):** **`D1`** (`MerchantAccount 1:N Store`), **`D2`** (independent `Store` operational scope), **`D3`** (Model C: exactly one Default `Catalog` per active `Store` via `StoreCatalogs.IsDefault bit NOT NULL DEFAULT (0)`; a `Catalog` may be Default for **at most one** `Store` within its `MerchantAccount` via `UX_StoreCatalogs_MerchantAccountId_CatalogId_IsDefault`; additional same-`MerchantAccount` attachments must be non-default; deterministic dual-Store lock on transfer; **12** required tests), **`D4`** (distinct `GTIN`, `MPN`, `Catalog SKU`, `Store SKU` + taxonomy/Category split + Store-specific pricing), **`D5`** (`AppUser → MerchantAccountMembership → StoreMembership` + separate `StoreCustomerProfile`), **`D6`** (`SalesChannel`/`StockLocation` independent, deferred to Stage 4). **`Region / Market`** is restored as a deferred Store-scoped commercial capability (NOT a Tenant, NOT an expansion of `D1–D6`). Authoritative register: [ADR-018-Owner-Decision-Proposal.md](./ADR-018-Owner-Decision-Proposal.md).
- **Approval vs implementation readiness:** Recording `D1–D6` as `APPROVED` does **not** accept the full `ADR-018` package, close `M0`, or authorize M1 implementation.

1. **Current-state vs historical sellable identity, retirement & concurrency:** Do **not** apply one current-state rule to all five tables. **`InventoryItems`** (current stock) & **`CartItems`** (active cart; **no silent reinterpretation** on first offer) follow current-state rules; **`StoreVariantOffer` retirement** is logical (no hard delete under `RESTRICT` deps; blocked from new carts/checkout). **`OrderItems`**, **`InventoryAdjustments`** (target: completed entry = historical ledger fact corrected via compensating adjustment; DB immutability **not** claimed without verified trigger/constraint), and **`StockCountLines`** remain valid after simple→variant conversion. Parent `StoreListings` row lock (`WITH (UPDLOCK, HOLDLOCK)`) serializes conversion, offer creation/retirement, and inventory mutations (Target Domain Model Section 2.1).
2. **Principal Key & FK completeness:** Separated into two explicit inventories in Target Domain Model Sections 3–4 (including **`CatalogProductMappings → StoreCatalogs(MerchantAccountId, StoreId, CatalogId)`**, **`MerchantBrandMappings` source ownership FKs in Stage 3A with target Brand FK deferred to Stage 3B**, fixed `PK_Stores`, `OrderItems → Orders`, `CustomerReturnItems → OrderItems(StoreId, Id)`, and explicit Stage 3B discovery items).
3. **Vertical compatibility:** `CommerceVertical` + `Catalog.PrimaryVerticalId` + `StoreSupportedVertical(StoreId, VerticalId)` (**domain/app-enforced** compatibility; SQL `CHECK` cannot query other tables).
4. **Attributes & Media:** `CatalogAttributeDefinition` (canonical `ProductAttributeValue`/`VariantAttributeValue`) vs retained `StoreAttributeDefinition` (strictly for **`StoreListingAttributeValue`**). **`ProductVariantMedia`** carries `MerchantAccountId NOT NULL` + FK to `Products(MerchantAccountId, CatalogId, Id)` alongside `ProductVariants` and `MediaAssets`, structurally proving same-`MerchantAccount` media ownership in SQL.
5. **Stage 3A persistent mapping & Stage 3B materialization:** Transitional mapping tables (`CatalogProductMappings`, `CatalogVariantMappings`, `MerchantBrandMappings`) with full PK/AK/FK contracts, explicit 9-step Stage 3B ownership materialization, **no silent Brand merging**, and retirement only after cutover acceptance. All `44` composite FKs and `2` SKU triggers stay untouched during Stage 3A.
6. **Pricing inheritance:** `StoreVariantOffer.CompareAtPriceMode = InheritListing | Override | None`; `InheritListing` inherits **`StoreListing.CompareAtPrice`** (NOT selling `Price`); `NULL` if listing has none.
7. **`OrderItem` Combined A+B:** Retains `StoreId` + legacy FKs during expand; adds `CatalogId`, `StoreListingId`, and nullable `StoreVariantOfferId`; drops legacy FKs only after verified parity, return/`RestockedVariantId`, and stock-count reconciliation.
8. **Application working-tree accuracy:** Corrected above — `feat/platform-audit-log` currently has active uncommitted user work.

---

## 3. Exact Current-vs-Target 48-Table Ownership Matrix

*(Contains **only** the `48` EF Core tables verified at `b8a091b` — excludes new uncommitted `PlatformAuditLogs` work and zero future tables counted.)*

| Existing Table(s) | Count | Current Ownership | Target Ownership | Migration Stage |
|---|---:|---|---|---|
| `Currencies`, `DataProtectionKeys`, `EmailCooldownReservations`, `EmailSuppressions` | **4** | Platform-global (no `StoreId`) | Platform-global | Existing |
| `AspNetRoles`, `AspNetRoleClaims`, `AspNetUserClaims`, `AspNetUserLogins`, `AspNetUserRoles`, `AspNetUserTokens` | **6** | Identity framework (role/user-keyed, no `StoreId`) | Identity framework *(NOT global business data)* | Stage 2 |
| `Stores` | **1** | Store root (no `StoreId`, no `MerchantAccountId`) | `MerchantAccount`-owned (`+MerchantAccountId`) | Stage 1 |
| `Brands` | **1** | `Store`-owned (`StoreId NOT NULL`) | `MerchantAccount`-owned (`MerchantAccountId` via `MerchantBrandMappings`) | Stage 3A/3B |
| `Categories` | **1** | `Store`-owned (`StoreId NOT NULL`) | `Store`-owned merchandising `Category` *(canonical taxonomy separate)* | Stage 3A/3B |
| `Products`, `ProductVariants`, `ProductOptions`, `ProductVariantOptionValues`, `ProductSpecifications`, `ProductImages` | **6** | `Store`-owned (`StoreId NOT NULL`) | `Catalog`-owned (`MerchantAccountId`, `CatalogId`) + split Media/Attributes | Stage 3A/3B |
| `ProductSkuRegistry` | **1** | `Store`-owned (`StoreId NOT NULL`, 2 triggers) | Redesigned per owner-approved **D4** SKU policy | Stage 3B |
| `CartAddOperations`, `CartItems`, `Carts`, `CheckoutRequests`, `OrderItems`, `Orders`, `OrderStatusHistories` | **7** | `Store`-owned (`StoreId NOT NULL`) | `Store`-owned (`OrderItems`: Combined A+B) | Stage 3B |
| `CustomerReturnItems`, `CustomerReturns`, `DeliveryZones`, `FulfillmentAttemptItems`, `FulfillmentAttempts`, `InventoryAdjustments`, `InventoryItems`, `StockCountLines`, `StockCountSessions` | **9** | `Store`-owned (`StoreId NOT NULL`) | `Store`-owned (`InventoryItems`: Option A; `StockLocation` deferred) | Stage 3B / 4 |
| `CashReconciliationSessions`, `CodCollectionLedgerEntries` | **2** | `Store`-owned (`StoreId NOT NULL`) | `Store`-owned *(append-only trigger preserved)* | Existing |
| `CustomerSavedProducts`, `MerchantInvitations`, `MerchantNotificationOutboxMessages`, `MerchantNotifications`, `MerchantSavedOrderViews`, `StoreSettings` | **6** | `Store`-owned (`StoreId NOT NULL`) | `Store`-owned *(invitations expanded to membership roles)* | Stage 2 / 3B |
| `MfaChallenges` | **1** | `Store`-owned (`StoreId NOT NULL`, `UserId`) | Auth/Security ownership (`UserId` + active scope) | Stage 2 |
| `AspNetUsers` | **1** | `StoreId NULLABLE` (`PlatformAdmin=NULL`) | Global `AppUser` *(post duplicate-email check; no auto-merge)* | Stage 2 |
| `EmailOutboxMessages` | **1** | `StoreId NULLABLE` (execution/payload scope) | Payload/execution-scoped (`StoreId` or platform) | Stage 2 |
| `SessionTickets` | **1** | `StoreId NULLABLE` (`PlatformAdmin=NULL`) | Auth/session ownership (`UserId` + active scope) | Stage 2 |
| **Total EF Core Tables** | **48** | `34 NOT NULL + 3 NULLABLE + 11 no StoreId` | Exact reconciliation (`4+6+1+1+1+6+1+7+9+2+6+1+1+1+1 = 48`) | — |

---

## 4. Official References
- Microsoft Learn: [EF Core 10 Foreign & Principal Keys](https://learn.microsoft.com/en-us/ef/core/modeling/relationships/foreign-and-principal-keys?view=efcore-10.0), [Alternate Keys](https://learn.microsoft.com/en-us/ef/core/modeling/keys?view=efcore-10.0), [Global Query Filters](https://learn.microsoft.com/en-us/ef/core/querying/filters?tabs=ef10), [ExecuteUpdate & ExecuteDelete](https://learn.microsoft.com/en-us/ef/core/saving/execute-insert-update-delete?view=efcore-10.0), [ASP.NET Core 10 Resource-Based Auth](https://learn.microsoft.com/en-us/aspnet/core/mvc/security/authorization/resource-based?view=aspnetcore-10.0), [SQL Server FKs](https://learn.microsoft.com/en-us/sql/relational-databases/tables/create-foreign-key-relationships?view=sql-server-ver17), [Unique & Check Constraints](https://learn.microsoft.com/en-us/sql/relational-databases/tables/unique-constraints-and-check-constraints?view=sql-server-ver17), [SQL Server RLS](https://learn.microsoft.com/en-us/sql/relational-databases/security/row-level-security?view=sql-server-ver17).
- OWASP: [Multi-Tenant Security](https://cheatsheetseries.owasp.org/cheatsheets/Multi_Tenant_Security_Cheat_Sheet.html), [Authorization](https://cheatsheetseries.owasp.org/cheatsheets/Authorization_Cheat_Sheet.html).
- GS1: [GTIN Management Standard](https://www.gs1.org/standards/id-keys/gtin), [Difference between GTIN, EAN, and UPC](https://support.gs1.org/support/solutions/articles/43000734124-what-is-the-difference-between-a-gs1-gtin-a-barcode-ean-and-a-upc-).
- Comparative Commerce Patterns: [Vendure Products](https://docs.vendure.io/current/framework/core-concepts/products), [Vendure Channels](https://docs.vendure.io/current/framework/core-concepts/channels), [Medusa Sales Channel](https://docs.medusajs.com/resources/commerce-modules/sales-channel).

---

## 5. Governance Status & M1 Entry Conditions (Formal Gates Unchanged)
- `M0 = HOLD` | `M0-OP4 = PENDING_OWNER_DECISION` *(`D1–D6` **`APPROVED`** `2026-12-23`; gate remains open until final document review & full ADR acceptance)* | `ADR-018 = PROPOSED` | `M1 = BLOCKED` | `PRODUCTION_READINESS = BLOCKED` | `M0-OP3 = OWNER_APPROVED_LOCAL_ONLY` *(does NOT establish Production Readiness)*.
- **M1 cannot start until:** (1) explicit Owner acceptance of the full `ADR-018` package, (2) `M0` formally approved `GO`, (3) `M0-OP4` gate formally closed, (4) required owner authorizations obtained, (5) implementation-specific brief approved, and (6) recovery/rollback evidence available.
