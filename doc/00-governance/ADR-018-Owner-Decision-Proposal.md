# ADR-018 — Owner Decision Proposal (`M0-OP4`)

**Status:** **`PROPOSED — PENDING EXPLICIT OWNER DECISION`**  
**Recommendation:** **Adopt `Option E` (Phased Hybrid) as an amendment/evolution of `ADR-018`**, rather than permanently locking RetailFlow into `Store-as-Tenant` (`Option A`).  
**Confidence Level:** **High** *(grounded in actual RetailFlow code `5be445d`, M0.4 schema facts, and official vendor/Microsoft/OWASP docs)*.

---

## 1. Executive Answers to the 12 Core Questions

1. **Is `Store-as-Tenant` appropriate long-term?** **No** — safe only for single-store MVP; expensive to retrofit once real merchants have multiple stores, shared staff, or shared billing.
2. **Introduce `MerchantAccount` before M1?** **Plan and decide now; implement in Stage 1 before accepting real external multi-merchant onboarding** *(do not mix with catalog migrations)*.
3. **Is `MerchantAccount` the top-level Tenant boundary?** **Yes** — owns commercial identity, billing, org-level staff, and store creation.
4. **Does `Store` remain an independent commerce-data scope?** **Yes** — `StoreId` stays on all 37+ operational tables and composite FKs.
5. **Need `SalesChannel` separately?** **Yes conceptually, deferred to Stage 4** — do not overload `Store` with POS/web/mobile/marketplace channels.
6. **`Product` ownership?** **Store-owned initially** (preserves all 44 existing composite FKs). Add optional merchant-level catalog/`StoreListing` only if cross-store reuse is confirmed.
7. **Store assortment, pricing, inventory?** Store-owned catalog/prices (`CompareAtPriceMode` explicit) + existing `InventoryItem(StoreId, ProductId, VariantId?)`; defer `StockLocation`/`InventoryLevel` to coordinated Stage 3/4 package.
8. **Multi-store user access?** Target global `AppUser` + `MerchantAccountMembership` + `StoreMembership` (reconciling current duplicate-email `AspNetUsers` index before external onboarding).
9. **Current DB relationships needing change?** `Stores` (add `MerchantAccountId`), `AspNetUsers` (email uniqueness / membership), `MerchantInvitations` (relax `CK_MerchantInvitations_Role = 2`), plus future Stage 3 catalog tables.
10. **Must implement before real external merchants?** `MerchantAccount` + membership auth (Stage 1), EF Core Global Query Filters + raw SQL audit + OWASP 2-merchant regression suite (Stage 2), plus M0.5 **Production Readiness** gaps (licensed SQL, `FULL` + log backups, WORM off-site, encrypted DP cert escrow).
11. **Safely postponed?** `SalesChannel` implementation, `StockLocation`/multi-warehouse, merchant-level shared catalog, `Project` layer, billing engine, SQL Server RLS (optional), DB-per-tenant tier.
12. **Top 5 expensive/irreversible mistakes to avoid:**
    1. Onboarding real multi-store merchants while `AspNetUsers` allows duplicate emails per store.
    2. Hard-coding `1 user = 1 store` (`store_id` claim) and `Role = 2` invitations deep into new APIs.
    3. Overloading `StoreType` or `Store` to represent verticals or sales channels.
    4. Mixing nullable `StoreId` platform templates and store-owned definitions in one attribute table.
    5. Storing money, SKU, inventory, or order snapshots in untyped JSON/EAV or trusting client-supplied `StoreId`/`TenantId`.

---

## 2. Explicit Owner Decisions Requested

| Decision | Options | Recommended | Owner Decision | Date |
|---|---|---|---|---|
| **D1 — Top-level Tenant** | `(A)` Keep `Store-as-Tenant` *(current `ADR-018` text)* vs **`(E)` `MerchantAccount → Store` (Phased Hybrid)** | **`(E)`** | `PENDING` | *(blank)* |
| **D2 — Catalog Ownership (Initial)** | **`Store-owned` initially** vs `Merchant-level master catalog` upfront | **`Store-owned` initially** | `PENDING` | *(blank)* |
| **D3 — `SalesChannel` & `StockLocation`** | Build in M1 vs **Defer to Stage 3/4 as separate bounded work packages** | **Defer** | `PENDING` | *(blank)* |
| **D4 — Multi-Vertical Catalog (ADR-018 pts 1–10, 12–13)** | Accept / Revise / Reject | **Accept (staged, additive-only)** | `PENDING` | *(blank)* |
| **D5 — Authorize M1 Stage 1 Planning** | Defer / Authorize planning only *(no migrations yet)* | **Defer until D1–D4 signed** | `PENDING` | *(blank)* |

## 3. Governance Status (Unchanged)
- **`M0-OP3`:** `OWNER_APPROVED_LOCAL_ONLY` (`RPO: 24 h max`, `RTO: 4 h max`, `2026-12-23`)
- **`M0-OP4`:** **`PENDING_OWNER_DECISION`**
- **`ADR-018`:** **`PROPOSED`** *(original file not modified)*
- **`M0`:** `HOLD` | **`M1`:** `BLOCKED` | **`PRODUCTION_READINESS`:** `BLOCKED`
