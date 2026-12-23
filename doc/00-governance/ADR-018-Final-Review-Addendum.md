# ADR-018 — Final Architecture Challenge & Decision Consolidation Addendum

**Status:** **`PROPOSED — PENDING_OWNER_DECISION (M0-OP4)`**  
**Date:** `2026-12-23`  
**Governance Baseline:** `2f63a5fdfebb7fc7318de14a1d1e0c2224557` (`ops/m0-3-live-sql-m0-4-readiness`, `main` @ `5be445d`)  
**Application Baseline (Read-Only):** `5be445d` (`fix/storefront-ui-and-tokens`; 7 unrelated pre-existing storefront UI modifications observed and untouched)

> **Purpose:** Resolve the remaining architectural ambiguities—specifically **Product/Catalog ownership**, **duplicate-email identity migration**, and **exact table ownership classification**—before any M1 implementation begins. Does **not** overwrite `ADR-018` or mark it `Accepted`.

---

## 1. Product & Catalog Ownership Challenge (A vs B vs C)

| Criterion | A: Store-Owned `Product` | B: Single Merchant Canonical `Catalog` + `StoreListing` | **C: Hybrid (`MerchantAccount` → 1+ `Catalogs` → `StoreListing`)** |
|---|---|---|---|
| **Multi-store (same vertical)** | Duplicates products; drift on specs/assets | Clean reuse | **Clean reuse** (1 shared `Catalog` attached to N Stores) |
| **Multi-store (different verticals)** | Isolated | **Clutters 1 catalog** across incompatible verticals | **Clean isolation** (`Electronics Catalog` → Store 1; `Fashion Catalog` → Store 2) |
| **Share selected products** | Copy/sync hacks | Supported via `StoreListing` | **Supported via `StoreListing` / `StoreAssortment`** |
| **Store-specific price / media / desc / publication** | Native on `Product` | Override on `StoreListing` | **Override on `StoreListing` / `StoreVariantOffer`** |
| **`ProductVariant` ownership** | `Store`-scoped | `MerchantAccount` canonical | **`Catalog`-scoped (`MerchantAccount` owner)**; availability/price per `StoreVariantOffer` |
| **Current composite FK blast radius** | None | **High** (refactor `CartItem`, `OrderItem`, `CustomerReturnItem`, `CustomerSavedProduct`, `InventoryItem`, `InventoryAdjustment`, `StockCountLine`) | **High if big-bang; Low-Medium via additive 1:1 `Catalog`-per-`Store` bridge** |
| **Query performance** | Simplest join | Extra join to `StoreListing` | Extra join to `StoreListing` (indexable by `(StoreId, IsPublished, ProductId)`) |
| **Reversibility** | Easy | Hard once shared | **High during Stage 3 expand-and-contract** |

**Verdict:** Existing `StoreId` foreign keys are **not** a sufficient long-term reason to lock RetailFlow into **Model A**. **Recommend Model C (`MerchantAccount → Catalog(s) → Product/Variant`, with `StoreListing` / `StoreVariantOffer` per `Store`) as the approved target catalog architecture**, implemented additively in **Stage 3** via a 1:1 default `Catalog` per existing `Store` (expand-and-contract) rather than a big-bang rewrite of all operational FKs in Stage 1.

---

## 2. Global User Identity & Duplicate-Email Collision Strategy

Current schema (`IdentityConfiguration.cs`): `AspNetUsers.StoreId` is nullable, and `UX_AspNetUsers_StoreId_NormalizedEmail` (`WHERE [StoreId] IS NOT NULL`) **allows the same normalized email to exist in multiple Stores as separate `AspNetUsers` rows**.

**Non-negotiable rule: NEVER merge existing user rows automatically.**

| Step | Action | Safety Gate |
|---|---|---|
| **1. Read-Only Pre-Flight Audit** | Query `NormalizedEmail` grouped with `COUNT(*) > 1` across `AspNetUsers` *(prior to any schema change)*. | Zero writes; report exact collision count. |
| **2. Zero Collisions Case** | Enforce global uniqueness on `AspNetUsers.NormalizedEmail`; backfill `MerchantAccountMembership` / `StoreMembership` from existing `StoreId` + role. | Reversible via retained legacy `StoreId` column during transition. |
| **3. Collisions Found Case** | Flag colliding accounts as **`MANUAL_RECONCILIATION_REQUIRED`**; keep separate rows untouched behind explicit owner-verified proof of identity (e.g., MFA/email verification per account) or reassign one account to an alternate email alias before enabling global unique index. | Never auto-merge password hashes, MFA keys, security stamps, orders, or audit logs. |
| **4. Post-Migration Runtime** | Authenticate global `AppUser` → load active `MerchantAccountMembership` & `StoreMembership` → validate requested `StoreId` on every request. Store switching re-validates membership server-side; revocation invalidates ticket/access immediately. | `TenantClaimMatchEndpointFilter` replaced by membership handler. |

---

## 3. Exact Resource Ownership Classification (No Indiscriminate IDs)

> **Rule:** Add `MerchantAccountId` or `StoreId` **only** where required for direct ownership, authorization, or composite FK integrity—never blindly on every table.

| Scope | Entities / Tables | Authorization & Relational Integrity |
|---|---|---|
| **Platform-global** | `Currencies`, `CommerceVertical`, `CapabilityDefinition`, `CommerceTaxonomyCategory`, `PlatformAttributeTemplate`, `UnitOfMeasure`, `EmailSuppressions`, `DataProtectionKeys`, `__EFMigrationsHistory` | Read-only for tenants; write restricted to `PlatformAdmin` (MFA + audit). |
| **`MerchantAccount`-owned** | `MerchantAccount`, `MerchantAccountMembership`, `Stores` *(FK `MerchantAccountId` + `UX(MerchantAccountId, Id)`)*, `Catalog` *(target)*, `MerchantProduct`/`Product`/`ProductVariant` *(target Model C)*, future billing/subscriptions | Derived from verified membership; composite FK `(MerchantAccountId, Id)`. |
| **`Store`-owned** | `StoreSettings`, `StoreVerticalProfile`, `StoreMembership`, `MerchantInvitations`, `Categories`, `StoreAttributeDefinition`, `StoreListing`/`StoreVariantOffer` *(target Model C)*, `Carts`, `CartItems`, `Orders`, `OrderItems`, `CustomerReturns`, `DeliveryZones`, `StockCountSessions`, `FulfillmentAttempts`, `CodCollectionLedgerEntries` | Membership + `StoreId`-scoped composite FKs `(StoreId, ResourceId)`. `StoreListing` must enforce `(MerchantAccountId, CatalogId)` compatibility! |
| **`SalesChannel`-owned** *(Stage 4)* | `SalesChannels`, `ChannelProductPublications`, `PublishableApiKeys`, channel price overrides | Explicit API-key/channel context on **all** storefront & custom routes. |
| **`StockLocation`-owned** *(Stage 3/4)* | `StockLocations`, `InventoryLevels` | Belongs to `Store` (or `MerchantAccount` if cross-store warehouse link enabled later). |
| **`User`-owned** | `AspNetUsers` *(global post-Stage 1)*, `SessionTickets`, `MfaChallenges`, `CustomerSavedProducts` *(also `StoreId`-scoped)* | Authenticated `UserId` match + store scope where applicable. |

---

## 4. Defense-in-Depth Summary
1. **Explicit Authorization Handler** (`AppUser` → active Membership → requested `MerchantAccountId` / `StoreId`) — primary enforcement.
2. **EF Core Global Query Filters** (Stage 2; currently **`0`** usages) — read safety net; audit `1` `FromSqlInterpolated` & `7` `ExecuteSql*` sites.
3. **Composite Unique Keys & FKs** — guarantees no cross-merchant/cross-store relational links.
4. **SQL Server RLS** — optional Stage 2/5 defense-in-depth (`SESSION_CONTEXT` reset on pooled connections required).
5. **Non-DB Isolation** — `merchant:{id}:store:{id}:...` cache keys, DB-checked media URLs, explicit `MerchantAccountId` + `StoreId` payload on background jobs/outbox.

---

## 5. Final Consolidated Decision Summary (`D1–D5`)

| ID | Decision | Status | Details |
|---|---|---|---|
| **D1** | `MerchantAccount` as top-level Tenant boundary | **`RECOMMENDED`** *(Pending Owner)* | Commercial ownership & top-level security boundary above `Store`. |
| **D2** | `Store` as operational commerce scope | **`RECOMMENDED`** *(Pending Owner)* | Secondary authorization boundary; retains `StoreId` on operational tables. |
| **D3** | Catalog & Product ownership (**Model C: Hybrid**) | **`RECOMMENDED`** *(Pending Owner)* | `MerchantAccount` owns 1+ `Catalogs`; `Store` attaches compatible `Catalog(s)` via `StoreListing`/`StoreVariantOffer` *(additive 1:1 bridge in Stage 3)*. |
| **D4** | Global User & Membership (`MerchantAccountMembership` + optional `StoreMembership`) | **`RECOMMENDED`** *(Pending Owner)* | Reconcile duplicate normalized emails **manually / never auto-merge** before enforcing global email uniqueness. |
| **D5** | `SalesChannel` & `StockLocation` separation | **`RECOMMENDED / DEFERRED`** | Conceptually independent from `Store`; implementation deferred to Stage 3/4. |

- **Owner-approved so far:** `M0-OP3` (`LOCAL_NON_PRODUCTION` only: `RPO: 24 h max`, `RTO: 4 h max`, `2026-12-23`).
- **Implemented:** Existing `StoreId` operational schema & 44 composite FKs (`5be445d`).
- **Deferred:** `SalesChannel` runtime, `StockLocation`/multi-warehouse, billing, optional SQL Server RLS, DB-per-tenant tier.
- **Unchanged gates:** `M0-OP4: PENDING_OWNER_DECISION` | `ADR-018: PROPOSED` | `M0: HOLD` | `M1: BLOCKED` | `PRODUCTION_READINESS: BLOCKED`.
