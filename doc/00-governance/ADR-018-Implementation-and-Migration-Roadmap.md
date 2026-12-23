# ADR-018 — Current-to-Target Gap Analysis & Migration Roadmap

**Status:** **`PROPOSED — PLANNING ARTIFACT`** *(no migrations authorized or executed)*  
**Application Baseline:** `5be445d121457e77a231264aa576152d0a6b42df`  
**Strategy:** Staged, additive, expand-and-contract evolution.

---

## 1. Current-to-Target Architecture Gap Analysis

| Entity / Subsystem | Current (`5be445d`) | Proposed Ownership | FK Enforced Today? | Required Change | Risk / Compatibility | Severity | Stage |
|---|---|---|---|---|---|---|---|
| **`MerchantAccount`** | Absent | Top-level Tenant | N/A | Add `MerchantAccounts` table + `Stores.MerchantAccountId` FK + `(MerchantAccountId, Id)` unique key | Low (additive backfill: 1 default account per existing store) | **CRITICAL** *(before real multi-merchant)* | **Stage 1** |
| **`AspNetUsers` / Identity** | `StoreId` nullable; duplicate emails allowed across stores (`UX_AspNetUsers_StoreId_NormalizedEmail`) | Global `AppUser` + Membership | Single `FK_AspNetUsers_Stores_StoreId` | Reconcile duplicate emails (if any), introduce `MerchantAccountMembership` & `StoreMembership` | **High if deferred** after real merchants join | **CRITICAL** *(before multi-store users)* | **Stage 1** |
| **`TenantClaimMatchEndpointFilter`** | Single `store_id` claim == `Store.StoreId` | Membership-validated `MerchantAccountId` + `StoreId` | App filter only | Validate active membership against requested Store | Medium (requires auth regression tests) | **CRITICAL** | **Stage 1** |
| **`MerchantInvitation`** | `CK_MerchantInvitations_Role` locked to `[Role] = 2` (`MerchantOwner`) | Merchant/Store-scoped invitations | Single `StoreId` FK | Expand allowed roles & membership target | Low-Medium | **HIGH** | **Stage 1** |
| **EF Core Global Query Filters** | **0** `HasQueryFilter` usages | Defense-in-depth on `StoreId` | No (manual `.Where`) | Add query filters + `SaveChanges` stamping + audit `1` `FromSql`/`7` `ExecuteSql` sites | Low-Medium | **HIGH** | **Stage 2** |
| **SQL Server RLS** | Absent | Optional defense-in-depth | No | Evaluate `SESSION_CONTEXT` policy + pool reset before production | Medium (ops/testing overhead) | **MEDIUM** | **Stage 2 / 5** |
| **`Store` & `StoreType`** | `StoreType` (`Physical`/`OnlineOnly`); no `PrimaryVertical` | Child of `MerchantAccount`; separate `StoreVerticalProfile` | `UX_Stores_Slug` | Add `MerchantAccountId` + `StoreVerticalProfile` | Low (additive) | **HIGH** | **Stage 1 / 3** |
| **`Product` / `Variant` / `Category`** | Store-owned; 44 composite FKs; text `ProductSpecification` & `ProductVariantOptionValue` | Store-owned initially; typed `StoreAttributeDefinition` & stable `CombinationFingerprint` | **Yes** (strong composite FKs) | Additive `PlatformAttributeTemplate`, `StoreAttributeDefinition`, `ProductOptionValue`, `CompareAtPriceMode` | Medium (preserve legacy columns during expand-and-contract) | **HIGH** | **Stage 3** |
| **`InventoryItem`** | `ProductId` req, `VariantId` null; single balance | Same + future `StockLocation`/`InventoryLevel` | **Yes** (`FK_InventoryItems_*`) | Defer multi-location until cart/order/returns/stock-count migrate together | High if partial | **MEDIUM** | **Stage 3 / 4** |
| **`SalesChannel` / `PublishableApiKey`** | Absent (slug route resolves `Store`) | Child of `Store` | N/A | Add `SalesChannels`, publication links, explicit scoping on custom routes | Low-Medium | **MEDIUM** | **Stage 4** |
| **Merchant-level Shared Catalog** | Absent | Optional `MerchantAccount` → `StoreListing` | N/A | Only if cross-store product reuse is confirmed | High if built prematurely | **LOW** | **Deferred** |

---

## 2. Staged Additive Roadmap

### Stage 0 — Architecture Foundation *(Current — M0.6)*
- **Goal:** Owner decides `M0-OP4` (`ADR-018` / `Option E` vs `Option A`), freezes ownership terminology, and keeps `StoreType` separate from `PrimaryVertical`.
- **Exit Criteria:** Signed owner decision record.

### Stage 1 — Tenant & Membership Foundation *(Before Real External Multi-Merchant Onboarding)*
- **Scope:** `MerchantAccount`, `Stores.MerchantAccountId`, `MerchantAccountMembership` / `StoreMembership`, duplicate-email reconciliation plan for `AspNetUsers`, membership-based authorization filter replacing single `store_id` claim assumption, expand `MerchantInvitation` role constraint.
- **Exit Criteria:** Existing single-store behavior preserved; migration backfill tested on restored copy (`RetailFlowProduct`); negative cross-merchant auth tests pass.

### Stage 2 — Data Isolation & Security Hardening
- **Scope:** EF Core Global Query Filters + `SaveChanges` validation, audit all `FromSql`/`ExecuteSql` sites, cache/background-job/storage tenant-context enforcement, OWASP 2-merchant regression suite. *(Optional SQL Server RLS evaluation.)*
- **Exit Criteria:** Zero cross-tenant leakage across CRUD, nested resources, bulk ops, cache, jobs, and raw SQL tests.

### Stage 3 — Multi-Vertical Commerce Catalog Foundation (Model C Hybrid)
- **Scope:** Additive `Catalog` (`MerchantAccount`-owned; 1:1 default `Catalog` backfilled per existing `Store`), `StoreListing` / `StoreVariantOffer` (store-specific price/media/publication), `StoreVerticalProfile`, `PlatformAttributeTemplate` + `StoreAttributeDefinition`, typed `ProductAttributeValue`/`VariantAttributeValue`, `ProductOptionValue` + `CombinationFingerprint`, explicit `CompareAtPriceMode`, `MediaAsset`/`ProductVariantMedia`.
- **Exit Criteria:** Additive migrations verified with rollback compatibility; `(MerchantAccountId, CatalogId)` compatibility enforced; `OrderItem` historical snapshots untouched. *(No big-bang rewrite of existing composite FKs in Stage 1.)*

### Stage 4 — Sales Channels & Extended Commerce
- **Scope:** `SalesChannel`, channel publication & API-key scoping (explicitly enforced on custom routes), `Region`/market rules, coordinated `StockLocation`/`InventoryLevel` work package.
- **Exit Criteria:** Storefront/channel API tests prove zero unpublished/other-channel leaks.

### Stage 5 — Advanced Multi-Tenant Operations *(Production Scale)*
- **Scope:** Tenant provisioning/offboarding, billing/quotas, cross-store analytics, per-tenant backup/restore tooling, optional dedicated DB tier for regulated/enterprise merchants.
- **Exit Criteria:** Production readiness gates (licensed SQL, `FULL` + log backups, WORM off-site, encrypted DP cert escrow) verified.
