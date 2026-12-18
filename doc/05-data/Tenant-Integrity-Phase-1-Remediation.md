# Tenant Relational Integrity — Phase 1

**Baseline:** `main` at `51177b52896903796ec910f6c583082b10ce90cc`  
**Working branch:** `fix/tenant-relational-integrity-phase-1`  
**Migration:** `20261218110000_EnforceTenantScopedForeignKeys`  
**Status:** Implemented in branch; SQL Server migration and integration tests still require execution.

## Objective

Enforce tenant ownership at the database boundary for records whose parent rows are also explicitly store-scoped. This is defense in depth in addition to endpoint authorization and service-level StoreId predicates.

## Relationships hardened

| Dependent | Composite principal key | Constraint |
|---|---|---|
| COD ledger entry → Order | `Orders(StoreId, Id)` | `FK_CodCollectionLedgerEntries_Orders_StoreId_OrderId` |
| COD ledger entry → Cash session | `CashReconciliationSessions(StoreId, Id)` | `FK_CodCollectionLedgerEntries_CashSessions_StoreId_CashSessionId` |
| COD ledger correction → Parent ledger entry | `CodCollectionLedgerEntries(StoreId, Id)` | `FK_CodCollectionLedgerEntries_Parent_StoreId_ParentEntryId` |
| Customer return → Order | `Orders(StoreId, Id)` | `FK_CustomerReturns_Orders_StoreId_OrderId` |
| Return item → Return | `CustomerReturns(StoreId, Id)` | `FK_CustomerReturnItems_Returns_StoreId_CustomerReturnId` |
| Return item → Order item | `OrderItems(StoreId, Id)` | `FK_CustomerReturnItems_OrderItems_StoreId_OrderItemId` |
| Return item → Product / Variant | `Products(StoreId, Id)` / `ProductVariants(StoreId, ProductId, Id)` | Composite product and variant FKs |
| Stock-count line → Session | `StockCountSessions(StoreId, Id)` | `FK_StockCountLines_Sessions_StoreId_StockCountSessionId` |
| Stock-count line → Product / Variant | `Products(StoreId, Id)` / `ProductVariants(StoreId, ProductId, Id)` | Composite product and variant FKs |
| Stock-count line → Inventory adjustment | `InventoryAdjustments(StoreId, Id)` | `FK_StockCountLines_InventoryAdjustments_StoreId_InventoryAdjustmentId` |

The required alternate keys are added to cash sessions, ledger entries, customer returns, inventory adjustments, and stock-count sessions. Existing alternate keys on Orders, OrderItems, Products, and ProductVariants are reused.

## Migration safety

Before adding constraints, the migration runs explicit orphan/cross-store preflight checks. It aborts with a distinct SQL error (51010–51020 and 51023) when it finds an invalid relationship. It does not rewrite, delete, or silently repair business records.

The migration removes redundant single-column foreign keys and their convention indexes where the new composite relationship replaces them. `Down()` removes the new constraints and restores the prior single-column relationships and indexes.

## Tests added

- `Sql_TenantScopedForeignKey_Rejects_CodLedgerEntry_Pointing_To_AnotherStoresOrder`
- `Sql_TenantScopedForeignKey_Rejects_CustomerReturn_Pointing_To_AnotherStoresOrder`
- `Sql_TenantScopedForeignKey_Rejects_StockCountLine_Attached_To_AnotherStoresSession`

These are SQL Server integration tests. They have been added but are not reported as passed until the SQL Server integration workflow executes successfully.

## Explicitly deferred

- `MerchantNotifications(StoreId, RecipientUserId)` and `MerchantSavedOrderViews(StoreId, OwnerUserId)` still have separate Store and User FKs. `RetailFlowIdentityUser.StoreId` is nullable for platform identities. Converting `(StoreId, Id)` into an EF principal alternate key may make the nullable StoreId required, which risks breaking the PlatformAdmin identity contract. These relationships need a dedicated membership/identity design rather than a rushed constraint.
- Return quantity over-allocation under concurrent requests is handled in Phase 2.
- Database-level append-only protection for financial ledger entries is handled in Phase 3.

## Validation gate

Do not merge or deploy this migration until:
1. The project builds and the EF migration model/snapshot are accepted by EF Core.
2. The migration applies to a disposable SQL Server database from the current migration baseline.
3. All new negative cross-tenant tests pass with SQL Server FK error 547 / EF `DbUpdateException`.
4. The existing full SQL integration suite passes.
5. The preflight checks are run against a representative target database before any deployment.
