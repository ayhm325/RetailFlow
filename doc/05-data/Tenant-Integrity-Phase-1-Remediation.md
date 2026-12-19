# Tenant Relational Integrity — Phase 1

**Baseline:** `main` at `51177b52896903796ec910f6c583082b10ce90cc`  
**Working branch:** `fix/tenant-relational-integrity-phase-1`  
**Integration commit:** `edffb8a260180d5357b00beaee62a35b762a7c09` (PR #63)  
**Migration:** `20261218110000_EnforceTenantScopedForeignKeys`  
**Status:** Integrated into `main`; migration and SQL Server regression coverage passed in the full CI run for integration commit `d036ec79330b0a07cbc280cc43d12e107d1caba0`.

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

## CI verification

The full RetailFlow CI run for main integration commit `d036ec79330b0a07cbc280cc43d12e107d1caba0` completed successfully:

- EF Core migration `20261218110000_EnforceTenantScopedForeignKeys` applied to the disposable SQL Server database.
- All three negative cross-tenant SQL Server tests passed (COD ledger, customer return, and stock-count line).
- SQL Integration Shards 1, 2, and 3 completed successfully.
- The full CI workflow, including Product Host build/unit/spike tests, frontend quality gates, Redis integration, browser E2E/Axe-Core shards, Windows PowerShell publish compatibility, and publish-artifact verification, passed.

This is CI evidence against disposable SQL Server infrastructure. It is not a production migration execution or approval to deploy.

## Explicitly deferred

- `MerchantNotifications(StoreId, RecipientUserId)` and `MerchantSavedOrderViews(StoreId, OwnerUserId)` still have separate Store and User FKs. `RetailFlowIdentityUser.StoreId` is nullable for platform identities. Converting `(StoreId, Id)` into an EF principal alternate key may make the nullable StoreId required, which risks breaking the PlatformAdmin identity contract. These relationships need a dedicated membership/identity design rather than a rushed constraint.
- Return quantity over-allocation under concurrent requests is handled in Phase 2.
- Database-level append-only protection for financial ledger entries is handled in Phase 3.

## Production validation boundary

Before deploying this migration to a target environment:

1. Run the documented orphan/cross-store preflight checks against a representative target database.
2. Review any preflight failures and remediate invalid business data through an approved, auditable process; do not bypass the migration guards or silently rewrite rows.
3. Confirm a current backup and a tested rollback/recovery plan.
4. Apply the migration through the restricted deployment identity and verify the resulting constraints.

The CI validation above satisfies the repository's disposable-SQL-Server test gate; it does not replace target-environment preflight or operational deployment approval.
