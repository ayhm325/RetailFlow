# Phase 7.0 — Database Relationship & Referential Integrity Audit

> [!NOTE] Reconciled Status (2026-12-04)
> This historical Phase 7.0 audit is preserved as a baseline record. Since this audit, `WP-04` (`FK_CartItems_Products_StoreId_ProductId`), `WP-03` (`FK_SessionTickets_AspNetUsers_UserId`, `FK_SessionTickets_Stores_StoreId`, `FK_AspNetUsers_Stores_StoreId`), `WP-05M` (`FK_CheckoutRequests_Orders_StoreId_OrderId`), and `20261204191035_AddBackendIntegrityAndIndexes` (`FK_OrderItems_Products_StoreId_ProductId`, `FK_Orders_DeliveryZones_StoreId_DeliveryZoneId`) have been implemented, bringing the schema to **35 physical foreign keys** on `feature/wp-b-supply-chain` (`1a20b7a6d95e46837a7afdd270742c3213be1dcd`). See [Database-Architecture.md](./Database-Architecture.md) and [EF-Migrations.md](./EF-Migrations.md) for current reality.

- **Audit Status:** `Partially Verified — Design Review & Documentation Reconciliation Complete; Implementation Not Approved` *(Phase 7.0.6 consolidation applied; last technical review Phase 7.0.5)*
- **Task Tier:** Tier 2 — Engineering Audit (Read-Only)
- **Repository:** `ayhm325/RetailFlow`
- **Local Worktree:** `C:\Users\ayhm3\source\RetailFlow`
- **Branch / Baseline Commit:** `main` @ `17d2882a521b5e6ac439ad9a11ac8bf7e922f956` (matches `origin/main`)
- **Database Audited:** `RetailFlowProduct` on local SQL Server `Ayhm` (`MSSQL17.MSSQLSERVER`, `Development`)
- **Framework:** .NET 10 / EF Core `10.0.15` / SQL Server

---

## 1. Scope and Baseline

This is a **read-only independent engineering audit** of all entity relationships, foreign keys, alternate keys, indexes, delete behaviors, tenant-isolation boundaries, and lifecycle semantics across the RetailFlow EF Core model and SQL Server physical schema.

- **Non-Scope / Strict Read-Only Compliance:** No production code, EF Core entity configurations, migrations, database schema, constraints, or data were modified. Only read-only metadata extraction, read-only SQL diagnostics, this audit report, and correction of the inaccurate ERD in `doc/05-data/Database-Architecture.md` were performed.
- **Baseline Verification:**
  - `git status --short --branch` → `## main...origin/main` (clean)
  - `HEAD` == `origin/main` == `17d2882a521b5e6ac439ad9a11ac8bf7e922f956`
  - `RetailFlowProduct` verified as local development database (`Server=.`, `MachineName=Ayhm`, Windows Integrated Auth).

---

## 2. Methodology and Sources

### Official Microsoft Technical References
1. **EF Core — Foreign and Principal Keys** (`https://learn.microsoft.com/en-us/ef/core/modeling/relationships/foreign-and-principal-keys`):
   - *EF Core behavior:* Alternate keys (`HasAlternateKey`) map to SQL Server `UNIQUE` constraints and allow composite tenant-scoped FKs such as `(StoreId, Id)`.
2. **EF Core — Relationships** (`https://learn.microsoft.com/en-us/ef/core/modeling/relationships`):
   - *EF Core behavior:* Conventions only discover relationships with navigation properties; unmapped `Guid` scalar properties (`StoreId`, `CustomerId`, `ProductId`, `OrderId`, `DeliveryZoneId`, `ActorUserId`, `ResolvedByUserId`) are **logical GUID references**, not FKs.
3. **EF Core — Cascade Delete** (`https://learn.microsoft.com/en-us/ef/core/saving/cascade-delete`):
   - *EF Core behavior:* Required FKs default to `DeleteBehavior.Cascade` unless overridden (e.g., `DeleteBehavior.Restrict`); SQL Server rejects schemas with multiple cascade paths (`Msg 1785`).
4. **SQL Server — Primary and Foreign Key Constraints** (`https://learn.microsoft.com/en-us/sql/relational-databases/tables/primary-and-foreign-key-constraints`):
   - *SQL Server behavior:* Foreign keys enforce referential integrity at commit/DML time (`NO_ACTION` / `CASCADE` / `SET_NULL`), and **SQL Server does not automatically create indexes on foreign key columns**.
5. **EF Core — Indexes** (`https://learn.microsoft.com/en-us/ef/core/modeling/indexes`):
   - *EF Core behavior:* EF Core creates non-unique indexes on FK columns by convention only when a relationship exists in the EF model; logical GUID references without EF relationships do not get automatic FK indexes.

---

## 3. EF Core Relationship Inventory

Extracted directly at runtime via `context.Model.GetEntityTypes()` and `GetForeignKeys()` against `RetailFlowDbContext` (`26` entity types, `28` foreign keys, `8` alternate keys, `0` shadow foreign keys, `1` shadow property `FulfillmentAttemptItem.RowVersion`).

| # | Principal | Dependent | FK Columns | Principal Key Columns | Required | Delete Behavior | Database FK |
|---|---|---|---|---|---|---|---|
| 1 | `AspNetRoles` | `AspNetRoleClaims` | `RoleId` | `Id` | Yes | `Cascade` | `FK_AspNetRoleClaims_AspNetRoles_RoleId` |
| 2 | `AspNetUsers` | `AspNetUserClaims` | `UserId` | `Id` | Yes | `Cascade` | `FK_AspNetUserClaims_AspNetUsers_UserId` |
| 3 | `AspNetUsers` | `AspNetUserLogins` | `UserId` | `Id` | Yes | `Cascade` | `FK_AspNetUserLogins_AspNetUsers_UserId` |
| 4 | `AspNetRoles` | `AspNetUserRoles` | `RoleId` | `Id` | Yes | `Cascade` | `FK_AspNetUserRoles_AspNetRoles_RoleId` |
| 5 | `AspNetUsers` | `AspNetUserRoles` | `UserId` | `Id` | Yes | `Cascade` | `FK_AspNetUserRoles_AspNetUsers_UserId` |
| 6 | `AspNetUsers` | `AspNetUserTokens` | `UserId` | `Id` | Yes | `Cascade` | `FK_AspNetUserTokens_AspNetUsers_UserId` |
| 7 | `Carts` | `CartItems` | `StoreId, CartId` | `StoreId, Id` (`AK_Carts_StoreId_Id`) | Yes | `Cascade` | `FK_CartItems_Carts_StoreId_CartId` |
| 8 | `Stores` | `Carts` | `StoreId` | `Id` | Yes | `Restrict` | `FK_Carts_Stores_StoreId` |
| 9 | `Stores` | `Categories` | `StoreId` | `Id` | Yes | `Restrict` | `FK_Categories_Stores_StoreId` |
| 10 | `Stores` | `CheckoutRequests` | `StoreId` | `Id` | Yes | `Restrict` | `FK_CheckoutRequests_Stores_StoreId` |
| 11 | `Stores` | `DeliveryZones` | `StoreId` | `Id` | Yes | `Restrict` | `FK_DeliveryZones_Stores_StoreId` |
| 12 | `FulfillmentAttempts` | `FulfillmentAttemptItems` | `StoreId, OrderId, FulfillmentAttemptId` | `StoreId, OrderId, Id` (`AK_FulfillmentAttempts_StoreId_OrderId_Id`) | Yes | `Restrict` | `FK_FulfillmentAttemptItems_FulfillmentAttempts_StoreId_OrderId_FulfillmentAttemptId` |
| 13 | `OrderItems` | `FulfillmentAttemptItems` | `StoreId, OrderId, OrderItemId` | `StoreId, OrderId, Id` (`AK_OrderItems_StoreId_OrderId_Id`) | Yes | `Restrict` | `FK_FulfillmentAttemptItems_OrderItems_StoreId_OrderId_OrderItemId` |
| 14 | `Orders` | `FulfillmentAttempts` | `StoreId, OrderId` | `StoreId, Id` (`AK_Orders_StoreId_Id`) | Yes | `Restrict` | `FK_FulfillmentAttempts_Orders_StoreId_OrderId` |
| 15 | `FulfillmentAttemptItems` | `InventoryAdjustments` | `StoreId, FulfillmentAttemptItemId` | `StoreId, Id` (`AK_FulfillmentAttemptItems_StoreId_Id`) | No | `Restrict` | `FK_InventoryAdjustments_FulfillmentAttemptItems_StoreId_FulfillmentAttemptItemId` |
| 16 | `OrderItems` | `InventoryAdjustments` | `StoreId, OrderId, OrderItemId` | `StoreId, OrderId, Id` (`AK_OrderItems_StoreId_OrderId_Id`) | Yes | `Restrict` | `FK_InventoryAdjustments_OrderItems_StoreId_OrderItemId` |
| 17 | `Orders` | `InventoryAdjustments` | `StoreId, OrderId` | `StoreId, Id` (`AK_Orders_StoreId_Id`) | Yes | `Restrict` | `FK_InventoryAdjustments_Orders_StoreId_OrderId` |
| 18 | `Products` | `InventoryAdjustments` | `StoreId, ProductId` | `StoreId, Id` (`AK_Products_StoreId_Id`) | Yes | `Restrict` | `FK_InventoryAdjustments_Products_StoreId_ProductId` |
| 19 | `Products` | `InventoryItems` | `StoreId, ProductId` | `StoreId, Id` (`AK_Products_StoreId_Id`) | Yes | `Restrict` | `FK_InventoryItems_Products_StoreId_ProductId` |
| 20 | `Orders` | `OrderItems` | `StoreId, OrderId` | `StoreId, Id` (`AK_Orders_StoreId_Id`) | Yes | `Restrict` | `FK_OrderItems_Orders_StoreId_OrderId` |
| 21 | `Currencies` | `Orders` | `CurrencyCode` | `Code` | Yes | `Restrict` | `FK_Orders_Currencies_CurrencyCode` |
| 22 | `Stores` | `Orders` | `StoreId` | `Id` | Yes | `Restrict` | `FK_Orders_Stores_StoreId` |
| 23 | `Orders` | `OrderStatusHistories` | `StoreId, OrderId` | `StoreId, Id` (`AK_Orders_StoreId_Id`) | Yes | `Restrict` | `FK_OrderStatusHistories_Orders_StoreId_OrderId` |
| 24 | `Products` | `ProductImages` | `StoreId, ProductId` | `StoreId, Id` (`AK_Products_StoreId_Id`) | Yes | `Restrict` | `FK_ProductImages_Products_StoreId_ProductId` |
| 25 | `Categories` | `Products` | `StoreId, CategoryId` | `StoreId, Id` (`AK_Categories_StoreId_Id`) | Yes | `Restrict` | `FK_Products_Categories_StoreId_CategoryId` |
| 26 | `Stores` | `Products` | `StoreId` | `Id` | Yes | `Restrict` | `FK_Products_Stores_StoreId` |
| 27 | `Currencies` | `StoreSettings` | `CurrencyCode` | `Code` | Yes | `Restrict` | `FK_StoreSettings_Currencies_CurrencyCode` |
| 28 | `Stores` | `StoreSettings` | `StoreId` | `Id` | Yes | `Restrict` | `FK_StoreSettings_Stores_StoreId` |

---

## 4. SQL Server Physical FK Inventory

Extracted from `sys.foreign_keys`, `sys.foreign_key_columns`, `sys.columns`, and `sys.key_constraints` on `RetailFlowProduct`:
- Total physical FKs: **28**
- `is_disabled = 0` on **all 28** FKs
- `is_not_trusted = 0` on **all 28** FKs
- `update_referential_action_desc = NO_ACTION` on **all 28** FKs
- `delete_referential_action_desc`: `CASCADE` on the 6 ASP.NET Identity FKs + `FK_CartItems_Carts_StoreId_CartId` (7 total); `NO_ACTION` (EF `Restrict`) on the remaining 21 domain FKs.

---

## 5. EF Model vs SQL Schema Comparison

- **1:1 Parity:** Every one of the **28** FKs in `RetailFlowDbContext` runtime metadata matches a physical FK in SQL Server `sys.foreign_keys` with identical column order, principal key, delete action, enabled (`0`), and trusted (`0`) state.
- **No Unreflected EF Relationships:** Zero EF relationships are missing from SQL Server, and zero SQL Server FKs are missing from the EF model.
- **Key/Index Observations:**
  - `OrderItems` defines two alternate keys (`AK_OrderItems_StoreId_Id` and `AK_OrderItems_StoreId_OrderId_Id`), where `AK_OrderItems_StoreId_Id` is currently unused by any FK (minor redundancy).
  - All 28 existing physical FKs have supporting indexes (via PK, AK, or dedicated non-unique/unique index).
  - **Missing Index on Logical Reference:** `SessionTickets.UserId` has no index (`SessionTickets` only has `PK_SessionTickets` on `Key`, `IX_SessionTickets_ExpiresAtUtc`, `IX_SessionTickets_AbsoluteExpiresAtUtc`), even though `AuthService` executes `Where(t => t.UserId == user.Id).ExecuteDeleteAsync(...)` on deactivation, password reset, and MFA changes (`src/RetailFlow.Infrastructure/Identity/AuthService.cs:365-367, 435-437, 760, 817`).

---

## 6. Candidate Relationship Analysis *(Historical Findings — Superseded by Later Phases / Section I)*

> **Note:** This section preserves the initial Phase 7.0 analysis. For authoritative current decisions (including the rejection of Option 2 under EF Core 10 and Direction 2 selection), see **Section I — Final Consolidated Engineering Decision Matrix**.

### A. Identity & Store
- **`AspNetUsers.StoreId -> Stores.Id` (Nullable):**
  - `PlatformAdmin` users have `StoreId = NULL`; `Customer` and `MerchantOwner` require `StoreId` (`RetailFlowIdentityUserConfiguration`, `UX_AspNetUsers_Platform_NormalizedEmail` filtered `StoreId IS NULL`, `UX_AspNetUsers_StoreId_NormalizedEmail` filtered `StoreId IS NOT NULL`).
  - `DeactivateUserAsync` (`src/RetailFlow.Infrastructure/Identity/AuthService.cs:349-370`) sets `IsActive = false` and revokes `SessionTickets` rather than deleting the user. `ScopedUserStore.DeleteAsync` (`src/RetailFlow.Infrastructure/Identity/ScopedUserStore.cs:117-124`) exists only as a store override; no endpoint/service hard-deletes users.
  - **Assessment:** Optional FK `AspNetUsers.StoreId -> Stores.Id` with `DeleteBehavior.Restrict` is **safe and recommended** (`Category 1`) so non-null `StoreId` values can never reference a non-existent store while preserving `NULL` for `PlatformAdmin`.
- **`SessionTickets.UserId -> AspNetUsers.Id` & `SessionTickets.StoreId -> Stores.Id`:**
  - `SessionTickets` (`src/RetailFlow.Infrastructure/Persistence/Configurations/IdentityConfiguration.cs:42-63`) are ephemeral auth tickets cleaned up by `MaintenanceBackgroundService` (`src/RetailFlow.Api/Hosting/MaintenanceBackgroundService.cs:68-77`) and `AuthService`.
  - **Tenant Consistency & `Guid.Empty` Gap:**
    1. Having two separate FKs (`SessionTickets.UserId -> AspNetUsers.Id` and `SessionTickets.StoreId -> Stores.Id`) **does NOT guarantee** that `SessionTickets.StoreId` matches `AspNetUsers.StoreId` (e.g., a ticket could reference User A in Store 1 while storing `StoreId = Store 2`, or `StoreId = NULL`).
    2. In `SqlSessionTicketStore.StoreAsync` (`src/RetailFlow.Api/Auth/SqlSessionTicketStore.cs:60-63`), if `ClaimTypes.NameIdentifier` is missing or unparseable, `userId` falls back to **`Guid.Empty`**, and `store_id` falls back to `null` (`RenewAsync` line `125` explicitly guards `existing.UserId != Guid.Empty`). Because `Guid.Empty` does not exist in `AspNetUsers`, adding `SessionTickets.UserId -> AspNetUsers.Id` without hardening `StoreAsync` would fail with SQL error `547` on any synthetic/invalid principal lacking a valid `NameIdentifier` GUID.
    3. **Composite FK `(StoreId, UserId)` vs `PlatformAdmin (StoreId = NULL)`:** Under SQL Server `MATCH SIMPLE` semantics, a composite FK `(StoreId, UserId) -> AspNetUsers(StoreId, Id)` **skips validation whenever any column in the FK is `NULL`**. Thus, when `SessionTickets.StoreId IS NULL` (normal for `PlatformAdmin`), SQL Server would not verify `UserId` existence or that the user's `AspNetUsers.StoreId` is also `NULL`.
  - **Candidate Alternatives (to be evaluated with Auth compatibility before choosing):**
    - *Option 1:* Single-column FK `SessionTickets.UserId -> AspNetUsers.Id` (`Cascade`, after hardening `StoreAsync` against `Guid.Empty`) + `IX_SessionTickets_UserId` + optional `SessionTickets.StoreId -> Stores.Id` (`NoAction`/`Restrict`) + **application-level invariant & integration tests** ensuring `SessionTickets.StoreId == AspNetUsers.StoreId`.
    - *Option 2:* `Option 1` **plus** composite FK `(StoreId, UserId) -> AspNetUsers(StoreId, Id)` (`NoAction`, requiring `AK_AspNetUsers_StoreId_Id`), which enforces `StoreId` consistency at DB level for all non-null store-scoped users while relying on `Option 1` + application invariant for `StoreId = NULL` (`PlatformAdmin`).

### B. Cart & Product
- **`CartItems(StoreId, ProductId) -> Products(StoreId, Id)`:**
  - `Products` already defines `AK_Products_StoreId_Id` (`StoreId, Id`).
  - `MerchantCatalogService` (`src/RetailFlow.Infrastructure/Catalog/MerchantCatalogService.cs:177-193`) only supports `ArchiveProductAsync` (`ProductStatus.Archived`); there is **no product hard-delete** anywhere in the codebase.
  - `CartService.GetCartAsync` (`src/RetailFlow.Infrastructure/Orders/CartService.cs:59-68`) skips missing products and marks archived products `available = false`; `CartService.UpsertItemAsync` (`lines 96-108`) requires `Published` + active category.
  - **Cascade Path Correction (SQL Server Rules):** Earlier reasoning claimed `Products -> CartItems (Cascade)` would cause multiple cascade paths via `Stores -> Carts -> CartItems`. **That claim was incorrect:** both `Stores -> Carts` and `Stores -> Products` (and `Categories -> Products`) use `DeleteBehavior.Restrict` (`NO_ACTION`), so **only one** cascade path (`Carts -> CartItems`) reaches `CartItems` from `Stores` or `Products` — no SQL Server `Msg 1785` multiple-cascade-path conflict exists here.
  - **Assessment:** Composite FK `CartItems(StoreId, ProductId) -> Products(StoreId, Id)` is **strongly recommended (`Category 1`)** with **`DeleteBehavior.Restrict`** — not because of multiple cascade paths, but due to **Product Lifecycle & Domain Policy**: products are archived rather than hard-deleted, `Restrict` matches RetailFlow's uniform domain aggregate policy, and `CartService` explicitly surfaces archived/unavailable products in carts rather than silently deleting `CartItems`.

### C. Customer References
- **`Carts(StoreId, CustomerId) -> AspNetUsers(StoreId, Id)`:**
  - `Carts` are live, mutable customer state (`StoreId` + `CustomerId` non-null). Requires a unique index/AK on `AspNetUsers(StoreId, Id)` (`StoreId IS NOT NULL` or composite AK; since `StoreId` is nullable for `PlatformAdmin`, a SQL Server composite FK cannot target a filtered unique index and would require `AK_AspNetUsers_StoreId_Id` on `(StoreId, Id)`).
  - **Assessment:** `Category 2 — Logical Reference` (or `Category 1` only if `AK_AspNetUsers_StoreId_Id` is added and `PlatformAdmin` never owns a cart). Keep as `Category 2` unless user hard-delete/anonymization policy is finalized.
- **`CheckoutRequests(StoreId, CustomerId) -> AspNetUsers(StoreId, Id)`:**
  - `CheckoutRequests` are 24-hour idempotency records (`ExpiresAtUtc`). Same `AK_AspNetUsers_StoreId_Id` prerequisite.
  - **Assessment:** `Category 2 — Logical Reference` (validated by auth/store context at request boundary).
- **`Orders(StoreId, CustomerId) -> AspNetUsers(StoreId, Id)`:**
  - `Orders` are **permanent historical/financial records**. If a customer account is ever deleted or anonymized in the future, an enforced FK with `Restrict` would block account deletion, while `Cascade` would destroy financial/audit history.
  - **Assessment:** `Category 3 — Historical / Snapshot Reference` (or `Category 2` with explicit retention/anonymization policy). **Do NOT add a blocking FK** without an approved account-anonymization ADR.

### D. Checkout Request
- **`CheckoutRequests(StoreId, OrderId) -> Orders(StoreId, Id)`:**
  - `CheckoutRequest.OrderId` is nullable (`NULL` during `InProgress` / `Failed`, populated on `Completed`). `MaintenanceBackgroundService` (`lines 110-160`) deletes expired `CheckoutRequests` after 24h without touching `Orders`.
  - **Critical Code-Path Discovery (`src/RetailFlow.Infrastructure/Orders/CheckoutService.cs:231-269`):** Inside the `ReadCommitted` transaction, `CheckoutService` runs `ExecuteUpdateAsync` to set `CheckoutRequests.OrderId = order.Id` at **lines 235-248 BEFORE** `SaveChangesAsync` inserts `order` into `Orders` at **line 267**!
  - **Assessment:** `Category 1 — FK Required` (`DeleteBehavior.Restrict`, optional `OrderId`), **GATED** on reordering `SaveChangesAsync()` (inserting `Order`) before `ExecuteUpdateAsync` (setting `CheckoutRequest.OrderId`) inside the same transaction; otherwise SQL Server will immediately fail checkout with FK error `547`.

### E. Historical & Audit References
- `OrderItem.ProductId`: **Category 3 — Historical / Snapshot Reference** (`OrderItems` snapshots `ProductName`, `Sku`, `UnitPrice`, `LineTotal` at checkout).
- `Order.DeliveryZoneId`: **Category 3 — Historical / Snapshot Reference** (`Orders` snapshots `DeliveryZoneName`, `DeliveryFee` at checkout; nullable).
- `OrderStatusHistory.ActorUserId`: **Category 3 — Historical / Snapshot Reference** (audit actor, nullable).
- `InventoryAdjustment.ActorUserId`: **Category 3 — Historical / Snapshot Reference** (audit actor, required).
- `FulfillmentAttempt.ResolvedByUserId`: **Category 3 — Historical / Snapshot Reference** (audit actor, nullable).
- `FulfillmentAttemptItem.ResolvedByUserId`: **Category 3 — Historical / Snapshot Reference** (audit actor, nullable).
- `FulfillmentAttemptItem.ProductId`: **Category 3 — Historical / Snapshot Reference** (already tenant-constrained to `OrderItems` via `FK_FulfillmentAttemptItems_OrderItems_StoreId_OrderId_OrderItemId`).

### F. DataProtectionKeys
- **`DataProtectionKeys`:** `Category 4 — Standalone Infrastructure Table`. Has **zero** foreign keys in EF Model, migrations, and SQL Server. The self-referencing relationship drawn in `doc/05-data/Database-Architecture.md` was documentation drift and has been corrected.

---

## 7. Orphan and Tenant Mismatch Query Results (`RetailFlowProduct`)

> **Important Qualification — Empty-Database Diagnostics Only:**
>
> `RetailFlowProduct` was freshly recreated in Phase 6.2 and contains **0 transactional rows** (only the 8 seeded `Currencies` rows). Therefore, the `0` orphan / `0` mismatch results below **do not prove historical or populated-data integrity**. Distinguish four separate verification levels:
> 1. **Schema-level evidence:** `sys.foreign_keys` (`is_disabled = 0`, `is_not_trusted = 0`) proves DB enforcement for the 28 existing FKs.
> 2. **Empty-database diagnostics:** The 14 anti-join queries below confirm the clean baseline state of `RetailFlowProduct` (`0` rows).
> 3. **Populated-data integrity verification:** *Not verified* (requires running these `NOT EXISTS` queries against a populated staging/production-like dataset).
> 4. **Regression tests proving rejection of invalid references:** Proposed per finding in Section 10; not yet implemented.

Executed read-only `SELECT` anti-join (`NOT EXISTS`) diagnostics on `RetailFlowProduct`:

| Check | Total Rows | Null Rows | Orphan / Cross-Tenant Mismatch Rows |
|---|---|---|---|
| `AspNetUsers -> Stores` | 0 | 0 | **0** |
| `SessionTickets -> AspNetUsers / Stores` | 0 | — | **0** (0 orphan users, 0 orphan stores, 0 store mismatches) |
| `CartItems -> Products (StoreId, ProductId)` | 0 | — | **0** |
| `Carts -> AspNetUsers (StoreId, CustomerId)` | 0 | — | **0** |
| `CheckoutRequests -> AspNetUsers (StoreId, CustomerId)` | 0 | — | **0** |
| `CheckoutRequests -> Orders (StoreId, OrderId)` | 0 | 0 | **0** |
| `Orders -> AspNetUsers (StoreId, CustomerId)` | 0 | — | **0** |
| `Orders -> DeliveryZones (StoreId, DeliveryZoneId)` | 0 | 0 | **0** |
| `OrderItems -> Products (StoreId, ProductId)` | 0 | — | **0** |
| `FulfillmentAttemptItems -> Products (StoreId, ProductId)` | 0 | — | **0** |
| `OrderStatusHistories -> AspNetUsers (ActorUserId)` | 0 | 0 | **0** |
| `InventoryAdjustments -> AspNetUsers (ActorUserId)` | 0 | — | **0** |
| `FulfillmentAttempts -> AspNetUsers (ResolvedByUserId)` | 0 | 0 | **0** |
| `FulfillmentAttemptItems -> AspNetUsers (ResolvedByUserId)` | 0 | 0 | **0** |

---

## 8. Delete Behavior Analysis

- **Store deletion:** Not supported; all store-owned tables use `DeleteBehavior.Restrict` (`NO_ACTION`) to prevent accidental multi-tenant data loss.
- **User deactivation vs deletion:** Users are soft-deactivated (`IsActive = false`, `SessionTickets` purged). Adding `SessionTickets.UserId -> AspNetUsers.Id` (`Cascade`) is safe and aligns with all other `AspNetUser*` tables; `AspNetUsers.StoreId -> Stores.Id` must be `Restrict` to avoid multiple cascade paths.
- **Product archiving:** Products are archived (`ProductStatus.Archived`), never hard-deleted. `CartItems(StoreId, ProductId) -> Products(StoreId, Id)` should use `Restrict` (not `Cascade`) to align with product archival semantics and avoid silent cart-item deletion — note that SQL Server would not hit a multiple-cascade-path error here because `Stores -> Carts` and `Stores -> Products` are both `Restrict` (`NO_ACTION`).
- **Checkout cleanup (`24h` retention):** `MaintenanceBackgroundService` deletes `CheckoutRequests` only; `CheckoutRequests(StoreId, OrderId) -> Orders(StoreId, Id)` with `Restrict` allows `CheckoutRequests` to be deleted freely without affecting `Orders`, while preventing an `Order` from being deleted while a live `CheckoutRequest` still references it.

---

## 9. Relationship Classification Matrix *(Historical Findings — Superseded by Section I)*

> **Note:** Initial Phase 7.0 classification; refer to **Section I — Final Consolidated Engineering Decision Matrix** for current approval and implementation status.

| Relationship / Column | Category | Rationale |
|---|---|---|
| All 28 existing physical FKs | **Category 1 — FK Required** | Enforced in both EF Core and SQL Server (`0` disabled, `0` untrusted). |
| `CartItems(StoreId, ProductId) -> Products(StoreId, Id)` | **Category 1 — FK Required** | Missing composite FK; prevents cross-tenant/orphan cart items (`Restrict`). |
| `AspNetUsers.StoreId -> Stores.Id` (nullable) | **Category 1 — FK Required** | Missing FK; prevents invalid non-null `StoreId` (`Restrict`). |
| `SessionTickets.UserId -> AspNetUsers.Id` (+ index) | **Category 1 — FK Required** | Missing FK & index; `AuthService` queries/deletes by `UserId` (`Cascade`). |
| `CheckoutRequests(StoreId, OrderId) -> Orders(StoreId, Id)` | **Category 1 — FK Required (Gated)** | Missing composite FK (`Restrict`); requires reordering `SaveChangesAsync` before `ExecuteUpdateAsync` in `CheckoutService.cs:235-267`. |
| `Carts(StoreId, CustomerId) -> AspNetUsers` | **Category 2 — Logical Reference** | Enforced by auth/store context; FK requires `AK_AspNetUsers_StoreId_Id`. |
| `CheckoutRequests(StoreId, CustomerId) -> AspNetUsers` | **Category 2 — Logical Reference** | Enforced by auth/store context; 24h ephemeral record. |
| `Orders(StoreId, CustomerId) -> AspNetUsers` | **Category 3 — Historical / Snapshot** | Financial order history must survive potential user anonymization/deletion. |
| `OrderItem.ProductId`, `FulfillmentAttemptItem.ProductId` | **Category 3 — Historical / Snapshot** | Product name/SKU/price snapshotted on `OrderItems`. |
| `Order.DeliveryZoneId` | **Category 3 — Historical / Snapshot** | Zone name/fee snapshotted on `Orders`. |
| `*.ActorUserId`, `*.ResolvedByUserId` | **Category 3 — Historical / Snapshot** | Audit trail actor IDs. |
| `__EFMigrationsHistory`, `DataProtectionKeys` | **Category 4 — Standalone Infrastructure** | Independent infrastructure tables with zero FKs. |

---

## 10. Confirmed Findings

1. **Finding F-01 [Medium] — Missing Composite FK `CartItems(StoreId, ProductId) -> Products(StoreId, Id)`**
   - **Evidence:** `src/RetailFlow.Infrastructure/Persistence/Configurations/CartConfiguration.cs:39-58` defines `UX_CartItems_StoreId_CartId_ProductId` but no FK to `Products(StoreId, Id)`.
   - **Impact:** Database does not prevent cross-tenant or non-existent `ProductId` insertion into `CartItems` outside `CartService`.
   - **Recommendation:** Add composite FK `(StoreId, ProductId) -> Products(AK_Products_StoreId_Id)` with `DeleteBehavior.Restrict` (grounded in product archival lifecycle and uniform domain `Restrict` policy; no multiple-cascade-path conflict exists because `Stores -> Carts` and `Stores -> Products` are `Restrict`).
   - **Regression Test:** Integration test attempting to insert `CartItem` with a `ProductId` from Store B under Store A's `StoreId` expects `DbUpdateException` (SQL `547`).

2. **Finding F-02 [Medium] — Missing FK & Supporting Index on `SessionTickets.UserId`, `Guid.Empty` Fallback, and Tenant Consistency**
   - **Evidence:** `src/RetailFlow.Infrastructure/Persistence/Configurations/IdentityConfiguration.cs:9-63`; `src/RetailFlow.Infrastructure/Identity/AuthService.cs:365-367, 435-437`; `src/RetailFlow.Api/Auth/SqlSessionTicketStore.cs:60-63, 125`.
   - **Impact:** `SessionTickets.Where(t => t.UserId == user.Id).ExecuteDeleteAsync()` performs a clustered index scan; non-null `AspNetUsers.StoreId` is not DB-verified against `Stores.Id`; `SqlSessionTicketStore.StoreAsync` falls back to `Guid.Empty` if `NameIdentifier` is invalid; and separate FKs (`UserId` + `StoreId`) do not enforce `SessionTickets.StoreId == AspNetUsers.StoreId` (while a composite FK `(StoreId, UserId)` is bypassed by SQL Server `MATCH SIMPLE` whenever `StoreId IS NULL` for `PlatformAdmin`).
   - **Recommendation:** Audit/harden `SqlSessionTicketStore.StoreAsync` against `Guid.Empty`, add `IX_SessionTickets_UserId` + FK `SessionTickets.UserId -> AspNetUsers.Id` (`Cascade`), add optional FK `AspNetUsers.StoreId -> Stores.Id` (`Restrict`), and evaluate Option 1 (separate FKs + application invariant) vs Option 2 (+ composite FK `(StoreId, UserId)` for non-null stores).
   - **Regression Test:** Integration tests verifying invalid `StoreId` on user creation fails with `547`, user deletion cascades `SessionTickets`, and cross-store `SessionTickets.StoreId` mismatch is rejected.

3. **Finding F-03 [Medium] — Missing Composite FK `CheckoutRequests(StoreId, OrderId) -> Orders(StoreId, Id)` & Execution-Order Coupling**
   - **Evidence:** `src/RetailFlow.Infrastructure/Persistence/Configurations/CheckoutRequestConfiguration.cs:23-39`; `src/RetailFlow.Infrastructure/Orders/CheckoutService.cs:231-269`.
   - **Impact:** `CheckoutRequests.OrderId` is unverified at DB level; **however**, `CheckoutService.cs:235-248` updates `CheckoutRequests.OrderId = order.Id` *before* `SaveChangesAsync()` at line `267` inserts `order`, so adding the FK without reordering those two statements inside the transaction will break checkout (`547`).
   - **Recommendation & Acceptance Conditions for Future Implementation:**
     - `Order` insert (`SaveChangesAsync`) must precede `CheckoutRequest.OrderId` FK assignment (`ExecuteUpdateAsync`).
     - Both operations must remain within the same explicit `ReadCommitted` transaction (`BeginTransactionAsync`).
     - `fencedRows == 0` must rollback the `Order` insert, `InventoryItem` updates, and `CartItem` deletions.
     - Lease recovery and stale-claim behavior must remain unchanged.
     - Reconciliation behavior (`ReconcileInNewScopeAsync`) must remain unchanged.
     - Add composite FK `(StoreId, OrderId) -> Orders(AK_Orders_StoreId_Id)` with `DeleteBehavior.Restrict`.
   - **Regression Test:** Existing checkout, lease-recovery, and concurrency tests + DB constraint test rejecting invalid `(StoreId, OrderId)` on `CheckoutRequests`.

4. **Finding F-04 [Low] — Documentation Drift in `doc/05-data/Database-Architecture.md` ERD**
   - **Evidence:** `doc/05-data/Database-Architecture.md:10-30` depicted non-existent physical FKs (`Stores -> AspNetUsers`, `Stores -> SessionTickets`, and a false self-referencing FK `DataProtectionKeys -> DataProtectionKeys`), while omitting `Orders -> Currencies`, `FulfillmentAttempts`, `FulfillmentAttemptItems`, `InventoryAdjustments`, and Identity child tables.
   - **Resolution:** Corrected in `doc/05-data/Database-Architecture.md` as part of this audit.

5. **Finding F-05 [Low] — Redundant Alternate Key `AK_OrderItems_StoreId_Id`**
   - **Evidence:** `src/RetailFlow.Infrastructure/Persistence/Configurations/OrderConfiguration.cs:98-99` defines both `AK_OrderItems_StoreId_OrderId_Id` and `AK_OrderItems_StoreId_Id`; only `AK_OrderItems_StoreId_OrderId_Id` is referenced by FKs (`FulfillmentAttemptItems`, `InventoryAdjustments`).

---

## 11. Recommended Changes, Risks & Prioritized Backlog *(Historical Findings — Superseded by Section I)*

> **Note:** `Historical Findings — Superseded by Section I (Final Consolidated Engineering Decision Matrix).` Section 11 is preserved for historical traceability; **Section I** is the authoritative reference in this report for current statuses and engineering decisions.

| Priority | Change Set | Scope | Risk / Trade-off |
|---|---|---|---|
| **P1** | `CartItems(StoreId, ProductId) -> Products(StoreId, Id)` (`Restrict`) | 1 config + 1 migration + test | Low risk; `AK_Products_StoreId_Id` already exists; `Restrict` preserves archived-product cart visibility. |
| **P1** | `SqlSessionTicketStore.StoreAsync` `Guid.Empty` hardening + `SessionTickets.UserId -> AspNetUsers.Id` (`Cascade`) + `IX_SessionTickets_UserId` + `AspNetUsers.StoreId -> Stores.Id` (`Restrict`) + tenant-consistency decision | 1 auth store + 1 config + 1 migration + tests | Medium risk; must harden `Guid.Empty` fallback and decide Option 1 vs Option 2 for `StoreId` consistency across `PlatformAdmin` (`NULL`) and store-scoped users. |
| **P2** | `CheckoutRequests(StoreId, OrderId) -> Orders(StoreId, Id)` (`Restrict`) + `CheckoutService` transaction statement reorder | 1 config + 1 service change + 1 migration + tests | Medium risk; must preserve `ReadCommitted` transaction atomicity, rollback on `fencedRows == 0`, lease recovery, and reconciliation. |

---

## 12. Corrected ERD

Updated in [`doc/05-data/Database-Architecture.md`](file:///c:/Users/ayhm3/source/RetailFlow/doc/05-data/Database-Architecture.md#L9-L55) with corrected Mermaid ER cardinalities (`Stores ||--o| StoreSettings`, `Products ||--o| InventoryItems`, `FulfillmentAttemptItems |o--o{ InventoryAdjustments`, `Stores |o..o{ AspNetUsers`, `Stores |o..o{ SessionTickets`, `Orders |o..o{ CheckoutRequests`), explicit inclusion of Customer & Historical references (`Carts.CustomerId`, `CheckoutRequests.CustomerId`, `Orders.CustomerId`, `Orders.DeliveryZoneId`), and clear labeling as **Selected Logical & Historical References** alongside **Physical Foreign Keys (28)** and **Standalone Infrastructure (`DataProtectionKeys`)**.

---

## 13. Verification Evidence

- EF Core runtime metadata extracted via `RetailFlowDbContext.Model.GetEntityTypes()` / `GetForeignKeys()` (`26` entity types, `28` FKs, `8` AKs).
- SQL Server system catalog (`sys.foreign_keys`, `sys.foreign_key_columns`, `sys.key_constraints`, `sys.indexes`, `sys.columns`) queried directly on `RetailFlowProduct` (`28` FKs, `0` disabled, `0` untrusted).
- Read-only `NOT EXISTS` orphan and cross-tenant mismatch queries executed across all `14` candidate/logical relationships (`0` orphans, `0` mismatches).


---

# Phase 7.0.2 / 7.0.3 — Final Referential Integrity Engineering Review & Corrections

- **Review Date:** 2026-11-28
- **Baseline:** `main` @ `17d2882a521b5e6ac439ad9a11ac8bf7e922f956`
- **Source Classification Key:** `[Official Documentation]` | `[Framework Source Code]` | `[Security Guidance]` | `[Expert Engineering Opinion]` | `[Project-Specific Architectural Decision]`

### Mandatory References & Classifications
- **SQL Server — Primary and Foreign Key Constraints** (`https://learn.microsoft.com/en-us/sql/relational-databases/tables/primary-and-foreign-key-constraints?view=sql-server-ver17`) — `[Official Documentation]`
- **SQL Server — Create Foreign Key Relationships** (`https://learn.microsoft.com/en-us/sql/relational-databases/tables/create-foreign-key-relationships?view=sql-server-ver17`) — `[Official Documentation]`
- **SQL Server — Referential Constraints (`MATCH_OPTION = SIMPLE`)** (`https://learn.microsoft.com/en-us/sql/relational-databases/system-information-schema-views/referential-constraints-transact-sql?view=sql-server-ver17`) — `[Official Documentation]`
- **SQL Server — Indexes** (`https://learn.microsoft.com/en-us/sql/relational-databases/indexes/indexes?view=sql-server-ver17`) — `[Official Documentation]`
- **EF Core 10 — Alternate Keys / Transactions / Saving Data / ExecuteUpdate** (`https://learn.microsoft.com/en-us/ef/core/modeling/keys`, `https://learn.microsoft.com/en-us/ef/core/saving/transactions`, `https://learn.microsoft.com/en-us/ef/core/saving/`) — `[Official Documentation]`
- **EF Core 10 Framework Source — `Property.cs` (Key Properties Non-Nullable Rule)** (`https://github.com/dotnet/efcore/blob/v10.0.0/src/EFCore/Metadata/Internal/Property.cs`) — `[Framework Source Code]` (EF Core throws if a property included in a Primary Key or Alternate Key is nullable/optional).
- **OWASP — Multi-Tenant Security Cheat Sheet** (`https://cheatsheetseries.owasp.org/cheatsheets/Multi_Tenant_Security_Cheat_Sheet.html`) — `[Security Guidance]` (composite keys are one defense-in-depth option alongside tenant context trust and negative integration tests, not a universal requirement).
- **Milan Jovanović — Multi-Tenant Applications With EF Core** (`https://milanjovanovic.tech/blog/multi-tenant-applications-with-ef-core`, published May 19, 2023) — `[Expert Engineering Opinion]` (EF Core query filter & tenant resolution patterns; predates .NET 10 / EF Core 10).

---

## Section A — Supporting Index Strategy (Corrected)

### A.1 Classification & `SHOWPLAN_TEXT` Qualification
- **Referential Integrity vs Index Requirement:** SQL Server does **not** require an index on dependent FK columns to enforce referential integrity (`[Official Documentation]`). An index on FK columns is a **query/DML performance optimization** (or operational risk mitigation against table scans on parent deletes/updates or frequent lookups), not a relational correctness requirement.
- **Estimated Plan Limitation (`SET SHOWPLAN_TEXT ON`):** All SQL Server plans below were captured using `SET SHOWPLAN_TEXT ON` on an empty development database (`RetailFlowProduct`, 0 transactional rows). `SHOWPLAN_TEXT` produces an **Estimated Execution Plan** without executing the query and therefore **cannot** prove Actual Logical Reads, Actual Rows, Actual CPU Time, Actual Duration, or production workload benefit.

### A.2 Candidate Index Evaluations
1. **`IX_SessionTickets_UserId` (`SessionTickets.UserId -> AspNetUsers.Id`):**
   - *FK Enforcement Need:* Not required by SQL Server to create/enforce the FK.
   - *Query Path:* `AuthService.DeactivateUserAsync` (`365-367`), `ResetPasswordAsync` (`435-437`), MFA revocation (`760, 817`), `SqlSessionTicketStore.RenewAsync` (`127-129`).
   - *Current Indexes / Leading Keys:* `PK_SessionTickets` (`Key`), `IX_SessionTickets_ExpiresAtUtc` (`ExpiresAtUtc`), `IX_SessionTickets_AbsoluteExpiresAtUtc` (`AbsoluteExpiresAtUtc`). None lead with `UserId`.
   - *Estimated Plan Observation:* `Clustered Index Scan(PK_SessionTickets, WHERE:(UserId=@1))`.
   - *Missing Runtime Evidence:* Actual logical reads / CPU / table size under production session concurrency.
   - *Write & Storage Cost:* Low (narrow `uniqueidentifier` non-clustered index on ephemeral session table).
   - *Final Decision:* **`Recommended`** (high operational priority for session revocation performance, **not** `Required` for FK integrity).
2. **`IX_CartItems_StoreId_ProductId` (`CartItems(StoreId, ProductId) -> Products(StoreId, Id)`):**
   - *FK Enforcement Need:* Not required by SQL Server to create/enforce the FK.
   - *Query Path:* Product-scoped cart lookups/checks (`CartService.GetCartAsync`, future Product delete/update FK checks).
   - *Current Index / Leading Keys:* `UX_CartItems_StoreId_CartId_ProductId` (`StoreId, CartId, ProductId`) (`CartConfiguration.cs:54-56`). Because `CartId` sits between `StoreId` and `ProductId`, SQL Server cannot seek on `(StoreId, ProductId)` (`[Official Documentation]`).
   - *Estimated Plan Observation:* `Index Seek(UX_CartItems_StoreId_CartId_ProductId, SEEK:(StoreId=@1), WHERE:(ProductId=@2))` — seeks on `StoreId` only, then scans all cart items in that store.
   - *Missing Runtime Evidence:* Actual per-store `CartItems` cardinality and read/write ratio.
   - *Write & Storage Cost:* Low-Medium (narrow 2-GUID index maintained on cart item mutations).
   - *Final Decision:* **`Recommended`** (conditional on workload / FK enforcement if `FK_CartItems_Products_StoreId_ProductId` is added).
3. **`IX_CheckoutRequests_StoreId_OrderId` (`CheckoutRequests(StoreId, OrderId) -> Orders(StoreId, Id)`):**
   - *FK Enforcement Need:* Not required by SQL Server.
   - *Query Path:* `MaintenanceBackgroundService` (`121-140`) queries by `(ExpiresAtUtc, Status, LeaseExpiresAtUtc)`, and `CheckoutService` queries by `(StoreId, CustomerId, IdempotencyKey)` or `Id`; no active runtime query filters by `(StoreId, OrderId)`.
   - *Current Index / Leading Keys:* `UX_CheckoutRequests_StoreId_CustomerId_IdempotencyKey` (`StoreId, CustomerId, IdempotencyKey`).
   - *Estimated Plan Observation:* `Clustered Index Scan(PK_CheckoutRequests, WHERE:(StoreId=@1 AND OrderId=@2))`.
   - *Filtered vs Unfiltered (`WHERE OrderId IS NOT NULL`):* `Unverified Workload Assumption` — `RetailFlowProduct` currently has `0` `CheckoutRequests` rows, so no Completed-vs-InProgress distribution can be asserted. Regardless, filtering requires `QUOTED_IDENTIFIER ON` and limits parameterized query reuse, while `MaintenanceBackgroundService` queries by `ExpiresAtUtc`. Filtered index is **Not Needed**.
   - *Missing Runtime Evidence:* Actual query workload needing `(StoreId, OrderId)` lookup.
   - *Write & Storage Cost:* Low, but unnecessary without a query path.
   - *Final Decision:* **`Optional`**.
4. **`IX_AspNetUsers_StoreId` (`AspNetUsers.StoreId -> Stores.Id`):**
   - *FK Enforcement Need:* Not required by SQL Server.
   - *Query Path:* `ScopedUserStore` queries filter by `(StoreId, Id/NormalizedEmail/NormalizedUserName)`.
   - *Current Index / Leading Keys:* `UX_AspNetUsers_StoreId_NormalizedEmail` (`StoreId, NormalizedEmail`, filtered `WHERE [StoreId] IS NOT NULL`).
   - *Estimated Plan Observation:* `Clustered Index Scan(PK_AspNetUsers, WHERE:(StoreId=@1))` because SQL Server cannot match a filtered index (`StoreId IS NOT NULL`) to a general parameterized `@1` predicate without `IS NOT NULL`.
   - *Missing Runtime Evidence:* Actual `Stores` delete/update frequency (currently `Stores` are never hard-deleted) and store-wide user listing metrics.
   - *Write & Storage Cost:* Very low.
   - *Final Decision:* **`Optional`** (do not duplicate without workload evidence).

### A.3 Index Decision Matrix

| Candidate FK | Current Supporting Index | Proposed Index | Estimated Plan (`SHOWPLAN_TEXT`) | Missing Runtime Evidence | Write Cost | Decision |
|---|---|---|---|---|---|---|
| `SessionTickets.UserId -> AspNetUsers.Id` | None | `IX_SessionTickets_UserId` | `Clustered Index Scan(PK_SessionTickets)` | Actual reads / session volume | Low | **Recommended** |
| `CartItems(StoreId, ProductId) -> Products(StoreId, Id)` | `UX_CartItems_StoreId_CartId_ProductId` | `IX_CartItems_StoreId_ProductId` | `Index Seek` on `StoreId` + residual `WHERE` on `ProductId` | Actual per-store cart item counts | Low-Medium | **Recommended** |
| `CheckoutRequests(StoreId, OrderId) -> Orders(StoreId, Id)` | None | `IX_CheckoutRequests_StoreId_OrderId` | `Clustered Index Scan(PK_CheckoutRequests)` | Actual `(StoreId, OrderId)` query workload | Low | **Optional** |
| `AspNetUsers.StoreId -> Stores.Id` | `UX_AspNetUsers_StoreId_NormalizedEmail` (filtered) | `IX_AspNetUsers_StoreId` | `Clustered Index Scan(PK_AspNetUsers)` | Actual store-wide query/delete workload | Very Low | **Optional** |

---

## Section B — Identity / Session Tenant Consistency (Corrected)

### B.1 `NameIdentifier` Validation (`SqlSessionTicketStore.StoreAsync:60-61`)
Current code:
```csharp
var userIdClaim = ticket.Principal.FindFirstValue(ClaimTypes.NameIdentifier);
var userId = Guid.TryParse(userIdClaim, out var parsedUserId) ? parsedUserId : Guid.Empty;
```
- **Defect:** Missing claim, malformed string, and `Guid.Empty` (`00000000-0000-0000-0000-000000000000`, which passes `Guid.TryParse`) all produce `Guid.Empty` (`RenewAsync:125` even guards `existing.UserId != Guid.Empty`).
- **SignIn Flows:** Normal ASP.NET Core Identity sign-ins (`RetailFlowClaimsPrincipalFactory`) emit `user.Id` (`Guid` != `Guid.Empty`). No anonymous/system `SessionTickets` exist in Product Host.
- **Required Validation Rules (per failure mode):**
  - *Missing / Malformed / `Guid.Empty` `NameIdentifier` in `StoreAsync`:* Reject before SQL persistence (`InvalidOperationException`), never coerce to `Guid.Empty`.
  - *User no longer exists or `IsActive == false` during request validation:* `RetailFlowCookieEvents.ValidatePrincipal` (`lines 113-119`) already rejects principal (`context.RejectPrincipal()`) and signs out (`SignOutAsync`).

### B.2 `store_id` Claim Validation (`SqlSessionTicketStore.StoreAsync:62-63`)
Current code:
```csharp
var storeIdClaim = ticket.Principal.FindFirstValue("store_id");
Guid? storeId = Guid.TryParse(storeIdClaim, out var parsedStoreId) ? parsedStoreId : null;
```
- **Defect:** Missing `"store_id"`, malformed `"store_id"`, and `Guid.Empty` are silently treated identically as `null`.
- **RetailFlow Accepted Roles (`AppRole`):** `PlatformAdmin`, `MerchantOwner`, `Customer`.
- **Required Validation Matrix:**

| Principal Role | `store_id` Claim | Expected Result |
|---|---|---|
| `PlatformAdmin` | Missing | **Accept** (`StoreId = null`) |
| `PlatformAdmin` | Valid `StoreId` | **Reject** |
| `PlatformAdmin` | Malformed / `Guid.Empty` | **Reject** |
| `Customer` of Store A | Store A | **Accept** |
| `MerchantOwner` of Store A | Store A | **Accept** |
| Tenant User (`Customer` / `MerchantOwner`) | Missing | **Reject** |
| Tenant User (`Customer` / `MerchantOwner`) | Malformed | **Reject** |
| Tenant User (`Customer` / `MerchantOwner`) | `Guid.Empty` | **Reject** |
| Tenant User of Store A | Store B | **Reject** |
| Unknown / Unsupported Role | Any | **Reject** (fail closed) |

### B.3 Authoritative User / Store Match & `ScopedUserStore` Boundary
- **Boundary Limitation:** Two separate FKs (`SessionTickets.UserId -> AspNetUsers.Id` and `SessionTickets.StoreId -> Stores.Id`) verify that each ID exists independently, **not** that `SessionTickets.StoreId == AspNetUsers.StoreId`.
- **7 Mandatory Invariants for `SessionTicket` Creation:** (1) `UserId` is valid non-empty `Guid`; (2) user exists in `AspNetUsers` (authoritative DB); (3) user `IsActive == true` (authoritative DB); (4) principal role matches user's actual `AspNetUserRoles` (authoritative DB); (5) user's `AspNetUsers.StoreId` matches session `StoreId` (authoritative DB); (6) `PlatformAdmin` has `StoreId == null`; (7) tenant user (`Customer`/`MerchantOwner`) has non-null valid `StoreId` in `Stores`.
- **`ScopedUserStore` / `IdentityLookupScope` Consideration:** `SqlSessionTicketStore` runs inside an isolated `IServiceScopeFactory.CreateAsyncScope()`, where `IIdentityLookupScopeAccessor.Current` may be `null` (`ScopedUserStore` fails closed when scope is missing). Verifying `AspNetUsers.StoreId` and `IsActive` inside `StoreAsync` must either run within an established `IdentityLookupScope` (matching the request's scope) or perform an explicit read-only projection query on `RetailFlowDbContext.Users` that compares `(u.Id == userId && u.IsActive && u.StoreId == expectedStoreId)` without relaxing `ScopedUserStore`'s fail-closed rules for general Identity operations.

### B.4 Option 1 (Current Recommendation) vs Option 2 (Not Approved)
- **Option 1 (`Approved Design Direction` — Pending Owner Sign-Off):**
  - `SessionTickets.UserId -> AspNetUsers.Id` (`DeleteBehavior.Cascade`) + `IX_SessionTickets_UserId` (`Recommended`).
  - `SessionTickets.StoreId -> Stores.Id` (`DeleteBehavior.NoAction`).
  - `AspNetUsers.StoreId -> Stores.Id` (`DeleteBehavior.Restrict` / SQL `NO_ACTION`).
  - **Scope of Guarantee:** SQL Server enforces that `UserId` exists and non-null `StoreId` exists; **SQL Server does NOT enforce `SessionTickets.StoreId == AspNetUsers.StoreId`**. That match is enforced by the strict application-level invariant in `StoreAsync` + `RetailFlowCookieEvents`, verified by **negative SQL Server integration tests** (not just unit tests).
- **Option 2 (`Not Approved — Current EF Core Model Compatibility Issue`):**
  - Proposing `AspNetUsers(StoreId, Id)` as a composite Alternate Key fails in **EF Core 10** because EF Core requires all key properties (Primary Key and Alternate Key) to be non-nullable (`[Framework Source Code]`: `Property.cs`), and `AspNetUsers.StoreId` is `Guid?` (`null` for `PlatformAdmin`). Furthermore, Alternate Keys are not interchangeable with filtered unique indexes, and SQL Server `MATCH_OPTION = SIMPLE` would still skip checking `(StoreId, UserId)` whenever `StoreId IS NULL`.
  - Converting `StoreId` to non-nullable or introducing a `ScopeId`/`TenantScopeId` discriminator is a **separate architectural decision requiring an ADR** (`Deferred Architecture Decision`).

### B.5 Delete Lifecycle Clarification
- `AuthService.DeactivateUserAsync` (`lines 349-370`) performs **Soft Deactivation** (`IsActive = false`, `UpdateSecurityStampAsync`, explicit `SessionTickets.ExecuteDeleteAsync`).
- `DeleteBehavior.Cascade` on `SessionTickets.UserId -> AspNetUsers.Id` applies **only to Hard Delete** (e.g., future admin/GDPR purge or `UserStore.DeleteAsync`), and does **not** replace explicit session revocation during Soft Deactivation, password reset, or MFA changes.

---

## Section C — Checkout Transaction Safety (Corrected)

### C.1 Current vs Proposed Statement Sequence (`CheckoutService.cs`)
- **Current Behavior (`lines 208-271`):** Stages `Order`, `OrderItems`, `InventoryItem.Reserve`, `CartItems.RemoveRange` in Change Tracker → `BeginTransactionAsync(ReadCommitted)` → `ExecuteUpdateAsync` sets `CheckoutRequests.OrderId = order.Id` (`lines 235-248`) → `fencedRows == 0` check → `SaveChangesAsync()` (`line 267`) → `CommitAsync()` (`line 269`).
- **Proposed Behavior (Future P2 — Not Yet Implemented):**
  1. `BeginTransactionAsync(IsolationLevel.ReadCommitted)`.
  2. `SaveChangesAsync()` (inserts `Order`, `OrderItems`, updates `InventoryItems`, deletes `CartItems`) — all within the same `DbContext` and explicit `tx`.
  3. `ExecuteUpdateAsync` on `CheckoutRequests` (sets `OrderId = order.Id`, `Status = Completed`, `CompletedAtUtc`, `ExpiresAtUtc`, fenced on `ClaimToken`, `Status == InProgress`, `LeaseExpiresAtUtc > completionNow`).
  4. If `fencedRows == 0`: rollback `tx`, clear Change Tracker, run `ReconcileInNewScopeAsync`.
  5. If `fencedRows == 1`: set `commitAttempted = true` immediately before `tx.CommitAsync()`.
  6. `tx.CommitAsync()`.

### C.2 Rollback Cancellation & Connection Failure Analysis
- **Current Gap (`line 252`):** `await tx.RollbackAsync(cancellationToken);` passes the HTTP request's `cancellationToken`.
  - *Cancellation before `RollbackAsync`:* `RollbackAsync(cancellationToken)` throws `OperationCanceledException` immediately without sending `ROLLBACK TRANSACTION`; cleanup relies on `await using var tx` (`DisposeAsync`), which attempts to roll back an uncommitted `SqlTransaction` synchronously/asynchronously unless the underlying `SqlConnection` is already closed/broken.
  - *Cancellation during `RollbackAsync`:* Can interrupt the client wait; SQL Server rolls back uncommitted transactions when the connection closes/resets, **provided** the connection is not pooled in a dirty state (ADO.NET resets connection state on return, or closes broken connections).
  - *Recommendation for Future P2:* Use a bounded non-request token (e.g., `CancellationToken.None` or a short `CancellationTokenSource` timeout such as 5s) on `tx.RollbackAsync(...)` so client disconnect does not abort explicit rollback, while still handling `SqlException`/broken connection via `try/finally` disposal and `ReconcileInNewScopeAsync`.
- **Commit Uncertainty (`commitAttempted`):** Setting `commitAttempted = true` immediately before `tx.CommitAsync()` preserves `ReconcileInNewScopeAsync` (`lines 296-307, 677-717`) so a dropped ACK after `CommitAsync` reconciles accurately.

### C.3 Deterministic Lost-Lease & Required SQL Server Integration Tests
All 6 scenarios must run against real **SQL Server** (no EF InMemory, no `Thread.Sleep`), using a **fresh `DbContext`** to assert final database state:
1. `Checkout_Success_InsertsOrderBeforeCompletingRequest`
2. `Checkout_LostLease_RollsBackOrderAndInventoryAndCartChanges` — uses `ICheckoutFinalizationHook` (`CheckoutService.cs:18-21, 226-229`) with an independent `DbContext` to expire/reclaim the `CheckoutRequest` `ClaimToken` before `tx`, then asserts in a fresh `DbContext` that `fencedRows == 0` rolled back `Orders`, `OrderItems`, `InventoryItems.Reserved`, and `CartItems`, while preserving the reclaimed/winning `CheckoutRequest` state.
3. `Checkout_InvalidStoreOrderReference_IsRejectedByCompositeForeignKey`
4. `Checkout_SaveChangesFailure_RollsBackAllWrites`
5. `Checkout_ConcurrentClaim_ReplayBehaviorRemainsUnchanged`
6. `Checkout_RequestCancelledBeforeRollback_StillRollsBackAndPreservesConsistency`

---

## Section D — Updated Prioritized Backlog

| Item | Category | Summary | Prerequisites |
|---|---|---|---|
| **B-01** | `Recommended — Pending Owner Approval` | Option 1 for Identity/Session FKs (`SessionTickets.UserId -> AspNetUsers.Id` `Cascade`, `SessionTickets.StoreId -> Stores.Id` `NoAction`, `AspNetUsers.StoreId -> Stores.Id` `Restrict`) + `IX_SessionTickets_UserId` (`Recommended`) | `Implementation Prerequisite`: harden `SqlSessionTicketStore.StoreAsync` (`NameIdentifier` + `Guid.Empty` + `store_id` + `SecurityStamp` + `RoleClaimType` vs DB role membership) + negative integration tests. |
| **B-02** | `Recommended — Pending Owner Approval` | `CartItems(StoreId, ProductId) -> Products(StoreId, Id)` (`Restrict`) + `IX_CartItems_StoreId_ProductId` (`Recommended`) | Negative cross-tenant `CartItem` integration test. |
| **B-03** | `Implementation Prerequisite` / `Pending Owner Approval` | `CheckoutRequests(StoreId, OrderId) -> Orders(StoreId, Id)` (`Restrict`) + `CheckoutService` statement reorder + bounded rollback token | Pass all 6 SQL Server checkout/rollback/cancellation integration tests. |
| **B-04** | `Pending Engineering Evidence` | Populated-data anti-join integrity check & actual workload query-plan verification for `IX_CheckoutRequests_StoreId_OrderId` / `IX_AspNetUsers_StoreId` | Staging/populated dataset + runtime Query Store / actual execution plans. |
| **B-05** | `Deferred Architecture Decision` | Option 2 / `ScopeId` (`TenantScopeId`) DB-level enforcement of `SessionTickets.StoreId == AspNetUsers.StoreId` across `PlatformAdmin` and store users | Formal ADR evaluating `AspNetUsers` domain/schema impact. |
| **B-06** | `Optional Optimization` | Remove redundant `AK_OrderItems_StoreId_Id` (`OrderConfiguration.cs:99`) | Confirm no external consumers reference the constraint name. |


---

# Phase 7.0.4 — ITicketStore Scope Boundary & Identity Validation Review

- **Review Date:** 2026-11-28
- **Baseline:** `main` @ `17d2882a521b5e6ac439ad9a11ac8bf7e922f956`
- **Audit Status:** `Partially Verified` *(analysis complete from source code; implementation & SQL Server integration tests not yet executed)*

---

## 1. DI Scope Boundary & Singleton/Scoped Lifetime Analysis

Verified directly from source:
1. `ITicketStore` (`SqlSessionTicketStore`) is registered as **Singleton** (`src/RetailFlow.Api/Hosting/ProductHostExtensions.cs:48, 69`) and attached to Cookie Authentication `options.SessionStore`.
2. `IIdentityLookupScopeAccessor` (`IdentityLookupScopeAccessor`) is registered as **Scoped** (`src/RetailFlow.Infrastructure/DependencyInjection.cs:59`).
3. `SqlSessionTicketStore.StoreAsync` (`src/RetailFlow.Api/Auth/SqlSessionTicketStore.cs:67`) creates a new **Child DI Scope** via `_scopeFactory.CreateAsyncScope()`.
4. **Child Scope Isolation:** Because `IIdentityLookupScopeAccessor` is `Scoped`, the instance resolved inside `StoreAsync`'s Child DI Scope is a fresh object with `Current == null` — it **does NOT inherit** `Current` from the active HTTP Request Scope (`src/RetailFlow.Infrastructure/Identity/IdentityLookupScope.cs:48-61`).
5. **Impact on `UserManager` / `ScopedUserStore`:** `ScopedUserStore.RequireCurrentScope()` (`src/RetailFlow.Infrastructure/Identity/ScopedUserStore.cs:310-315`) throws `InvalidOperationException("Identity lookup scope is not established. Unscoped Identity UserStore access is forbidden.")` if `UserManager` is invoked inside the Child Scope without first calling `SetCurrent(...)` on that Child Scope's `IIdentityLookupScopeAccessor`. Scoped services must **never** be injected directly into Singleton `SqlSessionTicketStore`.

---

## 2. Comparison: Direction 1 vs Direction 2

### Direction 1 — Server-Generated Principal Trust
- **Evidence:** All current Product Host sign-ins flow through `AuthService.RegisterCustomerAsync` (`AuthService.cs:120`) and `AuthService.SignInSessionAsync` (`AuthService.cs:1018-1020`), using `SignInManager` + `RetailFlowClaimsPrincipalFactory` (`lines 22-52`) after `ScopedUserStore` has already validated the user.
- **Limitation:** Trusts `AuthenticationTicket.Principal` claims without re-checking `AspNetUsers` at ticket-persistence time. If any future endpoint, handler, or test calls `HttpContext.SignInAsync(...)` with a stale, deactivated, or cross-tenant principal, `StoreAsync` would persist a valid `SessionTicket`.

### Direction 2 — Scoped User Revalidation (Inside Child DI Scope)
1. Parse and strictly validate `NameIdentifier`, `"store_id"`, and `ClaimTypes.Role` (Section 3 below).
2. Create Child DI Scope (`_scopeFactory.CreateAsyncScope()`).
3. Resolve the Child Scope's `IIdentityLookupScopeAccessor` and call `SetCurrent(IdentityLookupScope.ForPlatform())` for `PlatformAdmin`, or `SetCurrent(IdentityLookupScope.ForStore(storeId))` for `Customer`/`MerchantOwner`.
4. Resolve `UserManager<RetailFlowIdentityUser>` (backed by `ScopedUserStore` — **zero unscoped `UserStore` access**).
5. Load `user = await userManager.FindByIdAsync(userId)` (enforces existence and tenant `StoreId` match via `ScopedUserStore.EnsureUserMatchesCurrentScope`), verify `user.IsActive == true`, verify `user.StoreId == expectedStoreId`, and verify `await userManager.GetRolesAsync(user)` matches the principal's single role.
6. Reject with `InvalidOperationException` before `SessionTickets.Add(...)` / `SaveChangesAsync()` on any mismatch.

| Dimension | Direction 1 (Principal Trust) | Direction 2 (Scoped User Revalidation) |
|---|---|---|
| **Security (Defense in Depth)** | Relies on callers only using `AuthService` + `RetailFlowCookieEvents` on later requests | **Enforces all 7 invariants at ticket creation** via `ScopedUserStore` even for non-standard `SignInAsync` callers |
| **Complexity** | Low (claims-only validation) | Low-Medium (3 lines to set Child Scope + `UserManager` check) |
| **Performance** | Zero extra DB queries on sign-in | 1 PK user + role lookup **on sign-in only** (not per HTTP request) |
| **Consistency** | Claims could diverge from DB between `SignInAsync` and `StoreAsync` | User, Store, Role, and SecurityStamp consistency is verified at the time of revalidation, but is not atomically guaranteed through SessionTicket persistence under the current design |
| **Testability** | Easy to unit-test; weak against forged-principal regression | Directly testable in SQL Server integration tests (including Child Scope isolation) |

- **Recommended Decision:** **Direction 2 — Scoped User Revalidation** (pending owner sign-off) paired with `Option 1` FKs (`SessionTickets.UserId -> AspNetUsers.Id` `Cascade`, `SessionTickets.StoreId -> Stores.Id` `NoAction`, `AspNetUsers.StoreId -> Stores.Id` `Restrict`). It preserves `ScopedUserStore`'s zero-unscoped-access guarantee while closing the Child Scope gap cleanly.

---

## 3. Strict Claims & Role Validation Policy

### Claims Validation Policy (`SqlSessionTicketStore.StoreAsync`)
- **`ClaimTypes.NameIdentifier`:** Must appear **exactly once**, parse as `Guid`, and be `!= Guid.Empty`. Missing, duplicate, malformed, or `Guid.Empty` values must throw `InvalidOperationException` before SQL persistence.
- **`"store_id"`:** Must appear **at most once** (reject duplicate `"store_id"` claims).
  - For `PlatformAdmin`: `"store_id"` must be **missing** (`StoreId = null`). Any present `"store_id"` (valid, malformed, or `Guid.Empty`) is rejected.
  - For `Customer` / `MerchantOwner`: `"store_id"` must be **present**, parse as `Guid`, and be `!= Guid.Empty`. Missing, malformed, or `Guid.Empty` values are rejected.

### Role Validation Policy (`SqlSessionTicketStore.StoreAsync` & `GetLifetimes`)
- **Current Defect (`SqlSessionTicketStore.cs:178-191`):** `GetLifetimes` checks `IsInRole(PlatformAdmin)`, then `IsInRole(MerchantOwner)`, and silently defaults **any other/missing/unknown role** to `(CustomerIdleLifetime, CustomerAbsoluteLifetime)` — and does not reject multiple conflicting roles (e.g., `PlatformAdmin` + `Customer`).
- **Required Policy:** Extract all `principal.FindAll(ClaimTypes.Role)` (or identity role claims), require **exactly 1** distinct role belonging to `{PlatformAdmin, MerchantOwner, Customer}`. Reject missing roles, unknown/unsupported roles, and multiple conflicting roles with `InvalidOperationException` (never fall back to `Customer`).

---

## 4. Required SQL Server Integration Test Matrix

All tests must run against real **SQL Server** (not EF InMemory):

| # | Test Scenario | Expected Outcome |
|---|---|---|
| 1 | Tenant User (`Customer` / `MerchantOwner`) of Store A signs in | `SessionTicket` persisted with `UserId` and `StoreId = Store A` |
| 2 | Tenant User principal missing `"store_id"` reaches `StoreAsync` | Rejected (`InvalidOperationException`); 0 `SessionTickets` written |
| 3 | Tenant User of Store A with `"store_id" = Store B` reaches `StoreAsync` | Rejected by `ScopedUserStore` / revalidation; 0 `SessionTickets` written |
| 4 | `PlatformAdmin` without `"store_id"` signs in | `SessionTicket` persisted with `UserId` and `StoreId = NULL` |
| 5 | `PlatformAdmin` with `"store_id"` reaches `StoreAsync` | Rejected (`InvalidOperationException`); 0 `SessionTickets` written |
| 6 | Principal with unknown role or multiple conflicting roles reaches `StoreAsync` | Rejected (`InvalidOperationException`); `GetLifetimes` does not default to `Customer` |
| 7 | Deactivated user (`IsActive = false`) reaches `StoreAsync` | Rejected; 0 `SessionTickets` written |
| 8 | Child DI Scope starts with `IIdentityLookupScopeAccessor.Current == null`, sets scope before `UserManager` | Succeeds without unscoped `UserStore` access |
| 9 | Customer Registration auto-sign-in (`RegisterCustomerAsync`) | Succeeds end-to-end with valid `SessionTicket` |
| 10 | Standard Login & MFA Sign-in (`VerifyPasswordAndSignInAsync`) | Succeeds end-to-end with valid `SessionTicket` and `amr=mfa` |

---

## 5. Implementation Prerequisites (Before Writing Code or Migrations)
1. Owner approval of **Direction 2 + Option 1** (`IX_SessionTickets_UserId` + FKs).
2. Update `SqlSessionTicketStore.StoreAsync` and `GetLifetimes` per Section 2 & Section 3.
3. Add the 10 SQL Server integration tests above + negative FK constraint tests (`547`) before/alongside the EF Core migration.


---

# Phase 7.0.5 — Security Stamp & Identity Role Consistency Audit

- **Review Date:** 2026-11-28
- **Baseline:** `main` @ `17d2882a521b5e6ac439ad9a11ac8bf7e922f956`
- **Audit Status:** `Partially Verified` *(source-code & schema analysis complete; SQL diagnostics ran on empty `RetailFlowProduct` [`0` users]; implementation & tests not yet executed)*

---

## Section E — Security Stamp Consistency

### E.1 Current Behavior & Lifecycle
- `RetailFlowClaimsPrincipalFactory.GenerateClaimsAsync` (`src/RetailFlow.Infrastructure/Identity/RetailFlowClaimsPrincipalFactory.cs:22-24`) calls `base.GenerateClaimsAsync(user)` (`UserClaimsPrincipalFactory<TUser, TRole>` in ASP.NET Core Identity 10), which emits the Security Stamp claim using `IdentityOptions.ClaimsIdentity.SecurityStampClaimType` (`AspNet.Identity.SecurityStamp` by default).
- **Lifecycle:**
  1. User authenticates via `AuthService` -> `SignInManager` invokes `RetailFlowClaimsPrincipalFactory.GenerateClaimsAsync(user)`.
  2. `ClaimsPrincipal` includes `NameIdentifier`, `SecurityStampClaimType`, `RoleClaimType`, and `"store_id"` (for store users).
  3. `SignInManager` calls `HttpContext.SignInAsync(IdentityConstants.ApplicationScheme, principal, props)`.
  4. Cookie Handler invokes Singleton `ITicketStore` (`SqlSessionTicketStore.StoreAsync`) and persists `SessionTicket`.
  5. On eligible scoped HTTP requests, `RetailFlowCookieEvents.ValidatePrincipal` (`src/RetailFlow.Api/Auth/RetailFlowCookieEvents.cs:105`) calls `SecurityStampValidator.ValidatePrincipalAsync(context)`.
  6. `SecurityStampValidatorOptions.ValidationInterval` is configured as `TimeSpan.Zero` (`ProductHostExtensions.cs:73`). In ASP.NET Core Identity 10 (`SecurityStampValidator.cs`), the framework checks **`timeElapsed > ValidationInterval`** (strict `>`, not `>=`):
     - When `timeElapsed == ValidationInterval`, the revalidation condition is **not** triggered.
     - When `timeElapsed > ValidationInterval`, the condition is satisfied and validation executes if control flow reaches `SecurityStampValidator`.
     - With `ValidationInterval = TimeSpan.Zero`: `timeElapsed == TimeSpan.Zero` does **not** trigger validation, whereas `timeElapsed > TimeSpan.Zero` triggers validation.
  - **Constrained Scope of `ValidationInterval = TimeSpan.Zero`:** Validation occurs **only when execution actually reaches `SecurityStampValidator.ValidatePrincipalAsync`** (`RetailFlowCookieEvents.cs:105`). Execution returns *before* `SecurityStampValidator` on: (a) public routes without an established `IdentityLookupScope` (`lines 71-83`), (b) Store scope mismatch (`lines 90-94`, deferred to 403 authorization), (c) Platform scope mismatch (`lines 96-99`), and (d) protected endpoints without an established scope (fail-closed `RejectPrincipal()` at `lines 73-78`). It also does **not** prevent a stale `ClaimsPrincipal` from creating a `SessionTicket` inside `StoreAsync`.

### E.2 Proposed `StoreAsync` Security Stamp Validation
Inside `StoreAsync`'s Child DI Scope (using `IOptions<IdentityOptions>.Value.ClaimsIdentity.SecurityStampClaimType`, never a hardcoded claim name):
1. `SecurityStampClaimType` claim must appear **exactly once** and be non-empty/non-whitespace.
2. Reloaded `user` via `UserManager.FindByIdAsync` (`ScopedUserStore`) must exist and have `user.IsActive == true`.
3. `user.SecurityStamp` must be non-empty.
4. Principal Security Stamp must equal `user.SecurityStamp` (using `StringComparison.Ordinal` / `FixedTimeEquals` comparison, matching `SecurityStampValidator`'s exact equality check via `UserManager.GetSecurityStampAsync`).
5. Reject (`InvalidOperationException`) before `SessionTickets.Add(...)` / `SaveChangesAsync()` on any failure.

### E.3 Race Condition Assessment (TOCTOU Window)
> **Architectural Guarantee Statement:** *User, Store, Role, and SecurityStamp consistency is verified at the time of revalidation, but is not atomically guaranteed through SessionTicket persistence under the current design.*

| Scenario | Expected Analysis |
|---|---|
| `SecurityStamp` changed before `StoreAsync` revalidation | Direction 2 reloads `user` and **rejects** the stale principal |
| `SecurityStamp` changed between `StoreAsync` revalidation and `SaveChangesAsync` | **TOCTOU race remains**; `SessionTicket` with old stamp can be persisted |
| Stale `SessionTicket` arrives on an eligible protected request | `SecurityStampValidator` rejects it (`ValidationInterval = TimeSpan.Zero`) |
| Stale `SessionTicket` arrives on a public route without `IdentityLookupScope` | `SecurityStampValidator` is **not** invoked (`RetailFlowCookieEvents.cs:71-83`) |
| Connection / DB failure during persistence | No valid `SessionTicket` is committed |

**Locking & Concurrency Options Evaluated:**
1. **Option A — Accept TOCTOU window + `ValidationInterval = TimeSpan.Zero` on next eligible request (Recommended):** Zero extra lock contention/deadlock risk on `AspNetUsers`; relies on `RetailFlowCookieEvents` to reject on first scoped request.
2. **Option B — `IsolationLevel.Serializable` or `UPDLOCK` on `AspNetUsers` during `StoreAsync`:** Closes the TOCTOU window in SQL Server, but introduces lock contention and deadlock risk with concurrent `UpdateSecurityStampAsync` / session-revocation writes. Not recommended without demonstrated exploit/workload need.
3. **Option C — Optimistic `RowVersion` / stamp-fenced SQL insert:** Requires a custom SQL conditional insert or `AspNetUsers` concurrency token check; adds complexity.

**Current Decision:** Direction 2 remains **Recommended**, with atomic `SecurityStamp`/session persistence explicitly **not guaranteed**.

### E.4 Required Security Stamp Scenarios
- Valid current Security Stamp → **Accept**
- Missing / Duplicate / Empty Security Stamp Claim → **Reject**
- Stale Security Stamp → **Reject**
- Missing / Inactive database user → **Reject**
- Security Stamp changes between `FindByIdAsync` and `SaveChangesAsync` → Explicitly documented TOCTOU window; mitigated by `ValidationInterval = TimeSpan.Zero` on first request unless pessimistic locking is chosen.

---

## Section F — Identity Role Consistency

### F.1 Current Role Resolution Defects
1. `AuthService.ResolveSingleStoreRole` (`src/RetailFlow.Infrastructure/Identity/AuthService.cs:1221-1239`) checks `Contains(PlatformAdmin)` -> `null`, then `Contains(MerchantOwner)` -> `MerchantOwner`, then `Contains(Customer)` -> `Customer`. **Defect:** It does not reject a user who holds **both** `MerchantOwner` and `Customer` (silently picks `MerchantOwner`) or `PlatformAdmin` + `Customer` (returns `null`, failing login only incidentally), nor does it reject an extra unknown role alongside a valid one.
2. `SqlSessionTicketStore.GetLifetimes` (`src/RetailFlow.Api/Auth/SqlSessionTicketStore.cs:178-191`) silently defaults **any** missing or unknown role to `(CustomerIdleLifetime, CustomerAbsoluteLifetime)` and does not reject multiple conflicting roles.
3. `ScopedUserStore.EnsureRoleAllowedInScope` (`ScopedUserStore.cs:337-365`) prevents `PlatformAdmin` in Store scope and non-`PlatformAdmin` in Platform scope, but does **not** enforce "exactly 1 role per user".

### F.2 `RoleClaimType` vs Database Role Membership (`AspNetUserRoles`)
- **Actual Product Host Configuration (`DependencyInjection.cs:64-85`):** `AddIdentityCore<RetailFlowIdentityUser>(...)` does **not** override `ClaimsIdentity.RoleClaimType`, `UserIdClaimType`, or `SecurityStampClaimType`. Thus ASP.NET Core Identity 10 defaults apply (`RoleClaimType = ClaimTypes.Role` = `http://schemas.microsoft.com/ws/2008/06/identity/claims/role`). No `AspNetRoleClaims` or `AspNetUserClaims` using `RoleClaimType` exist in `RetailFlowProduct` (`0` rows).
- **ASP.NET Core Identity 10 Behavior (`UserClaimsPrincipalFactory.cs` — `[Framework Source Code]`):** `GenerateClaimsAsync` adds claims from (1) `UserManager.GetRolesAsync` (`AspNetUserRoles`), (2) `RoleManager.GetClaimsAsync` (`AspNetRoleClaims`), and (3) `UserManager.GetClaimsAsync` (`AspNetUserClaims`). Therefore, `Principal.FindAll(RoleClaimType).Count() == 1` does **not** prove `AspNetUserRoles` has 1 row if `AspNetRoleClaims` or `AspNetUserClaims` ever use `RoleClaimType`.
- **Options Evaluated for Principal Role Claims:**
  - *Option 1 — Reserve `RoleClaimType` exclusively for role memberships* (forbid `RoleClaimType` in `AspNetUserClaims`/`AspNetRoleClaims`).
  - *Option 2 — Separate permission/privilege claim type* (use a dedicated claim type such as `"permission"`, never `RoleClaimType`).
  - *Option 3 — Explicit membership validation* (`UserManager.GetRolesAsync` for DB membership + distinct-role check on `RoleClaimType`; cannot distinguish a membership claim from an extra `RoleClaimType` claim with the same type & value).
- **Confirmed Database Rule & Selected Direction:**
  - **Database:** **Exactly One Supported Database Role Membership** in `AspNetUserRoles` (`{PlatformAdmin, MerchantOwner, Customer}`). Reject 0 memberships, >1 memberships, unknown role memberships, and role/store scope mismatches.
  - **Principal:** Reserve `RoleClaimType` exclusively for role memberships (Options 1 + 2), require **exactly 1** `RoleClaimType` claim matching the single DB role from `UserManager.GetRolesAsync(user)`, and fail-closed `GetLifetimes` (never default unknown/missing roles to `Customer`).
  - **Compatibility with `PlatformAdminEnrollment`:** Preserved (`AuthService.cs:983-994`; do not require `amr=mfa` in `StoreAsync`).

---

## Section G — Existing Identity Data Diagnostics (`RetailFlowProduct`)

Executed read-only `SELECT` aggregated diagnostics against `RetailFlowProduct` on `Ayhm` (`MSSQL17.MSSQLSERVER`) — zero PII, emails, password hashes, security stamps, or ticket values accessed or printed:

| Diagnostic Metric | Observed Count | Classification |
|---|---|---|
| `TotalUsers`, `PlatformAdminCount`, `CustomerCount`, `MerchantOwnerCount` | `0`, `0`, `0`, `0` | `Not Verified — No Representative Rows` |
| `UsersWithZeroRoles`, `UsersWithMultipleRoles`, `UsersWithUnsupportedRole` | `0`, `0`, `0` | `Not Verified — No Representative Rows` |
| `PlatformAdminWithStoreId`, `CustomerWithNullStoreId`, `MerchantOwnerWithNullStoreId`, `StoreUsersWithMultipleRoles` | `0`, `0`, `0`, `0` | `Not Verified — No Representative Rows` |
| `InactiveUsersWithSessionTickets`, `SessionStoreMismatchCount`, `OrphanSessionTickets`, `GuidEmptySessionTickets`, `TenantSessionTicketsWithNullStoreId` | `0`, `0`, `0`, `0`, `0` | `Not Verified — No Representative Rows` |

- **Limitation:** Because `RetailFlowProduct` was freshly recreated in Phase 6.2, it has `0` users and `0` session tickets. Zero violations here do **not** verify historical/production data integrity.

---

## Section H — Session Creation Lifecycle & Integration Test Plan

### H.1 Reviewed Sign-In Flows (`AuthService.cs` & `ProductHostExtensions.cs`)
- **Middleware Order (`ProductHostExtensions.cs:224-229`):** `UseRouting()` → `UseRateLimiter()` → `UseMiddleware<RetailFlowIdentityScopeMiddleware>()` → `UseAuthentication()`. Request Scope remains independent of `ITicketStore`'s Child DI Scope.

| Sign-in Flow | Source Location | Principal Factory | Role Claims | `store_id` Claim | Security Stamp | `StoreAsync` Expected |
|---|---|---|---|---|---|---|
| Customer Registration auto-sign-in | `AuthService.cs:104-121` | `RetailFlowClaimsPrincipalFactory` (committed `tx` before `SignInAsync`) | `Customer` (1) | Store `Guid` | Current `user.SecurityStamp` | **Accept** |
| Store User / Customer Login | `AuthService.cs:218-224, 998, 1020` | `RetailFlowClaimsPrincipalFactory` | `Customer` (1) | Store `Guid` | Current `user.SecurityStamp` | **Accept** |
| MerchantOwner Login | `AuthService.cs:218-224, 998, 1020` | `RetailFlowClaimsPrincipalFactory` | `MerchantOwner` (1) | Store `Guid` | Current `user.SecurityStamp` | **Accept** |
| PlatformAdmin Login (MFA verified) | `AuthService.cs:253, 998, 1019` | `RetailFlowClaimsPrincipalFactory` + `amr=mfa` | `PlatformAdmin` (1) | Missing (`null`) | Current `user.SecurityStamp` | **Accept** |
| `PlatformAdminEnrollment` (pre-MFA) | `AuthService.cs:983-994, 1020` | `RetailFlowClaimsPrincipalFactory` (no `amr=mfa`) | `PlatformAdmin` (1) | Missing (`null`) | Current `user.SecurityStamp` | **Accept** |
| `EnableTwoFactorAsync` | `AuthService.cs:564-647` | `RetailFlowClaimsPrincipalFactory` + `amr=mfa` | User's single role | Store `Guid` or missing (`PlatformAdmin`) | Rotated inside `tx` before `SignInSessionAsync` | **Accept** (re-issues MFA session, `revokeOtherSessions: true`) |
| `ConfirmTwoFactorReplacementAsync` | `AuthService.cs:686-771` | None (`SignOutAsync` at `line 766`) | — | — | Rotated + tickets deleted (`758-760`) | N/A (signs out; no new ticket) |
| `DisableTwoFactorAsync` | `AuthService.cs:773-828` | None (`SignOutAsync` at `line 823`) | — | — | Rotated + tickets deleted (`815-817`) | N/A (signs out; no new ticket) |
| `RegenerateRecoveryCodesAsync` | `AuthService.cs:830-870` | `RetailFlowClaimsPrincipalFactory` (`mfaVerifiedInSession: currentHadMfa`) | User's single role | Store `Guid` or missing (`PlatformAdmin`) | Rotated (`856`) before `SignInSessionAsync` (`865`) | **Accept** (re-issues session preserving `amr=mfa`, `revokeOtherSessions: true`) |

### H.1b Corrected MFA Session Lifecycle Matrix
| Operation | Security Stamp | Existing Tickets | New SignIn | `amr=mfa` |
|---|---|---|---|---|
| `EnableTwoFactorAsync` (`564-647`) | Rotated (`626`) | Other sessions revoked (`revokeOtherSessions: true` on `RenewAsync`/`SignInSessionAsync`) | **Yes** (`642`) | **Yes** (`642`) |
| `ConfirmTwoFactorReplacementAsync` (`686-771`) | Rotated (`746`) | Deleted (`758-760`) | **No** (`SignOutAsync` at `766`) | No new ticket |
| `DisableTwoFactorAsync` (`773-828`) | Rotated (`814`) | Deleted (`815-817`) | **No** (`SignOutAsync` at `823`) | No new ticket |
| `RegenerateRecoveryCodesAsync` (`830-870`) | Rotated (`856`) | Other sessions revoked (`revokeOtherSessions: true` at `865`) | **Conditional** (`HttpContext != null` at `863`) | Preserves `currentHadMfa` (`855, 865`) |
| `PlatformAdminEnrollment` (`983-994`) | Current valid stamp | Not revoked | Restricted session (`isPersistent: false`) | **No** |

### H.2 Proposed SQL Server Integration Tests (18 Cases — Fresh `DbContext` Assertions, No InMemory, No `Thread.Sleep`)
- **Security Stamp (5):** `StoreAsync_ValidSecurityStamp_PersistsSessionTicket`, `StoreAsync_MissingSecurityStampClaim_RejectsTicket`, `StoreAsync_DuplicateSecurityStampClaims_RejectsTicket`, `StoreAsync_StaleSecurityStamp_RejectsTicket`, `StoreAsync_InactiveUser_RejectsTicket`.
- **Roles & Scope (9):** `StoreAsync_ValidCustomerRoleAndStore_PersistsTicket`, `StoreAsync_ValidMerchantOwnerRoleAndStore_PersistsTicket`, `StoreAsync_ValidPlatformAdminWithoutStore_PersistsTicket`, `StoreAsync_MultipleDatabaseRoles_RejectsTicket`, `StoreAsync_PrincipalRoleDoesNotMatchDatabaseRole_RejectsTicket`, `StoreAsync_UnknownRole_RejectsTicket`, `StoreAsync_MissingOrDuplicateRoleClaims_RejectsTicket`, `StoreAsync_TenantUserMissingStoreClaim_RejectsTicket`, `StoreAsync_PlatformAdminWithStoreClaim_RejectsTicket`.
- **Lifecycle Compatibility (4):** `CustomerRegistration_AutoSignIn_PersistsSessionTicket`, `StandardLogin_PersistsSessionTicket`, `MfaLogin_PersistsSessionTicket`, `PlatformAdminEnrollmentSession_RemainsSupported`.
- **MFA Lifecycle (4):** `EnableTwoFactor_ReissuesMfaVerifiedSession`, `ConfirmTwoFactorReplacement_RevokesSessionsAndSignsOut`, `DisableTwoFactor_RevokesSessionsAndSignsOut`, `RegenerateRecoveryCodes_ReissuesSessionAndPreservesMfaState`.

---

## Section I — Final Consolidated Engineering Decision Matrix

This matrix is the **single authoritative reference** for current decisions across Phases 7.0–7.0.6.

| Finding / Item | Current Direction | Priority | Evidence Status | Owner Approval | Implementation Status |
|---|---|---|---|---|---|
| `SessionTickets.UserId -> AspNetUsers.Id` (`Cascade`) | **Approved & Implemented (M2 / WP-03)** | P1-A | EF runtime + disposable SQL Server 2025 `11/11` verified (`Gate E` pending for target) | `Gate C2 Approved` (`Gate E` pending) | `Implemented (M2: 20261202081232)` |
| `SessionTickets.StoreId -> Stores.Id` (`NoAction`) | **Approved & Implemented (M2 / WP-03; App invariant)** — does not enforce `SessionTickets.StoreId == AspNetUsers.StoreId` | P1-A | EF runtime + disposable SQL Server 2025 `11/11` verified | `Gate C2 Approved` (`Gate E` pending) | `Implemented (M2: 20261202081232)` |
| `AspNetUsers.StoreId -> Stores.Id` (`Restrict`) | **Approved & Implemented (M2 / WP-03; nullable for `PlatformAdmin`)** | P1-A | EF runtime + disposable SQL Server 2025 `11/11` verified | `Gate C2 Approved` (`Gate E` pending) | `Implemented (M2: 20261202081232)` |
| **Option 1** (`Direction 2` Scoped User Revalidation + direct FKs + strict `NameIdentifier`/`store_id`/`SecurityStamp`/`RoleClaimType`) | **Approved & Implemented (WP-01, WP-02, WP-03)** | P1-A | Merged on `main` (`WP-01`, `WP-02` PR `#22`) + `M2` validated locally | `Gate A1/A2/B/C2 Approved` | `Implemented` |
| **Option 2** (`AK_AspNetUsers_StoreId_Id` composite FK on nullable `StoreId`) | **Not Approved** (EF Core 10 non-nullable key blocker; `ScopeId` requires ADR) | Deferred | EF Core 10 `Property.cs` + SQL `MATCH SIMPLE` verified | `Deferred ADR` | `Not Implemented` |
| `IX_SessionTickets_UserId` (+ EF convention `IX_SessionTickets_StoreId`) | **Approved & Implemented (M2 / WP-03)** | P1-A | EF runtime + `sys.indexes` verified on disposable SQL Server | `Gate C2 Approved` (`Gate E` pending) | `Implemented (M2: 20261202081232)` |
| `CartItems(StoreId, ProductId) -> Products(StoreId, Id)` (`Restrict`) | **Approved & Merged (M1 / WP-04)** | P1-B | Merged in `main` (`b524e2a`, PR `#19`) & CI SQL 2022 passed | `Gate A3/C1 Approved` | `Implemented & Merged` |
| `IX_CartItems_StoreId_ProductId` | **Approved & Merged (M1 / WP-04)** | P1-B | Merged in `main` (`b524e2a`, PR `#19`) & CI SQL 2022 passed | `Gate A3/C1 Approved` | `Implemented & Merged` |
| `CheckoutRequests(StoreId, OrderId) -> Orders(StoreId, Id)` (`Restrict`) | **Recommended** (gated on `WP-05M` / `Gate C3`) | P2 | Source & schema verified | `Pending Gate C3` | `Not Implemented` |
| `CheckoutService` statement reorder (`SaveChangesAsync` before `ExecuteUpdateAsync`) | **Approved & Merged (WP-05 / WP-06B)** | P2 | Merged in `main` (`a3cd862`, PR `#21`) & CI SQL 2022 passed | `Gate A4/D Approved` | `Implemented & Merged` |
| Cancellation-safe `tx.RollbackAsync` (bounded non-request token) | **Approved & Merged (WP-05)** | P2 | Merged in `main` (`a3cd862`, PR `#21`) & CI SQL 2022 passed | `Gate A4/D Approved` | `Implemented & Merged` |
| `IX_CheckoutRequests_StoreId_OrderId` & `IX_AspNetUsers_StoreId` | **Optional Optimization** | P3 | `SHOWPLAN_TEXT` Estimated Plan only (`Unverified Workload Assumption`) | `Pending Owner Approval` | `Not Implemented` |
| Remove redundant `AK_OrderItems_StoreId_Id` | **Optional Optimization** | P3 | Schema verified (`OrderConfiguration.cs:99`) | `Pending Owner Approval` | `Not Implemented` |

---

## Section J — Reproducible Read-Only SQL Diagnostics

Executed on local SQL Server `Ayhm` (`MSSQL17.MSSQLSERVER`), database **`RetailFlowProduct`** (`Development`). All queries are **SELECT-only**, produce aggregated counts only (zero PII/secrets), resolve role names from `AspNetRoles`, and parameterize `@RoleClaimType` from `IdentityOptions.ClaimsIdentity.RoleClaimType` (`http://schemas.microsoft.com/ws/2008/06/identity/claims/role`):

```sql
DECLARE @RoleClaimType nvarchar(256) = N'http://schemas.microsoft.com/ws/2008/06/identity/claims/role';

-- 1. User counts by StoreId
SELECT StoreId, COUNT(*) AS UserCount FROM AspNetUsers GROUP BY StoreId ORDER BY StoreId;

-- 2-14. Aggregated Identity, Role, Claim, and SessionTicket diagnostics
SELECT
  (SELECT COUNT(*) FROM AspNetUsers) AS TotalUsers,
  (SELECT COUNT(*) FROM AspNetUsers u JOIN AspNetUserRoles ur ON u.Id = ur.UserId JOIN AspNetRoles r ON ur.RoleId = r.Id WHERE r.Name = 'PlatformAdmin') AS PlatformAdminCount,
  (SELECT COUNT(*) FROM AspNetUsers u JOIN AspNetUserRoles ur ON u.Id = ur.UserId JOIN AspNetRoles r ON ur.RoleId = r.Id WHERE r.Name = 'Customer') AS CustomerCount,
  (SELECT COUNT(*) FROM AspNetUsers u JOIN AspNetUserRoles ur ON u.Id = ur.UserId JOIN AspNetRoles r ON ur.RoleId = r.Id WHERE r.Name = 'MerchantOwner') AS MerchantOwnerCount,
  (SELECT COUNT(*) FROM AspNetUsers u WHERE NOT EXISTS (SELECT 1 FROM AspNetUserRoles ur WHERE ur.UserId = u.Id)) AS UsersWithZeroRoles,
  (SELECT COUNT(*) FROM (SELECT UserId FROM AspNetUserRoles GROUP BY UserId HAVING COUNT(*) > 1) t) AS UsersWithMultipleRoles,
  (SELECT COUNT(*) FROM AspNetUsers u JOIN AspNetUserRoles ur ON u.Id = ur.UserId JOIN AspNetRoles r ON ur.RoleId = r.Id WHERE r.Name NOT IN ('PlatformAdmin','MerchantOwner','Customer')) AS UsersWithUnsupportedRole,
  (SELECT COUNT(*) FROM AspNetUsers u JOIN AspNetUserRoles ur ON u.Id = ur.UserId JOIN AspNetRoles r ON ur.RoleId = r.Id WHERE r.Name = 'PlatformAdmin' AND u.StoreId IS NOT NULL) AS PlatformAdminWithStoreId,
  (SELECT COUNT(*) FROM AspNetUsers u JOIN AspNetUserRoles ur ON u.Id = ur.UserId JOIN AspNetRoles r ON ur.RoleId = r.Id WHERE r.Name IN ('Customer','MerchantOwner') AND u.StoreId IS NULL) AS TenantUsersWithNullStoreId,
  (SELECT COUNT(*) FROM SessionTickets st JOIN AspNetUsers u ON st.UserId = u.Id WHERE u.IsActive = 0) AS InactiveUsersWithSessionTickets,
  (SELECT COUNT(*) FROM SessionTickets st JOIN AspNetUsers u ON st.UserId = u.Id WHERE ISNULL(st.StoreId, '00000000-0000-0000-0000-000000000000') <> ISNULL(u.StoreId, '00000000-0000-0000-0000-000000000000')) AS SessionStoreMismatchCount,
  (SELECT COUNT(*) FROM SessionTickets st WHERE NOT EXISTS (SELECT 1 FROM AspNetUsers u WHERE u.Id = st.UserId)) AS OrphanSessionTickets,
  (SELECT COUNT(*) FROM SessionTickets st WHERE st.UserId = '00000000-0000-0000-0000-000000000000') AS GuidEmptySessionTickets,
  (SELECT COUNT(*) FROM SessionTickets st JOIN AspNetUsers u ON st.UserId = u.Id WHERE u.StoreId IS NOT NULL AND st.StoreId IS NULL) AS TenantSessionTicketsWithNullStoreId,
  (SELECT COUNT(*) FROM AspNetUserClaims WHERE ClaimType = @RoleClaimType) AS UserClaimsWithRoleClaimType,
  (SELECT COUNT(*) FROM AspNetRoleClaims WHERE ClaimType = @RoleClaimType) AS RoleClaimsWithRoleClaimType,
  (SELECT COUNT(*) FROM (SELECT RoleId FROM AspNetRoleClaims WHERE ClaimType = @RoleClaimType GROUP BY RoleId) t) AS RolesWithExtraRoleClaims;
```

- **Observed Result on `RetailFlowProduct`:** All counts = `0` (`AspNetRoles` = `3`: `Customer`, `MerchantOwner`, `PlatformAdmin`). Classified as **`Not Verified — No Representative Rows`**.
