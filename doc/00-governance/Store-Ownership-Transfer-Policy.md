# Store Ownership Transfer Policy (Model C)

**Status:** **`DEFERRED — FUTURE STEP / NOT PLANNED NOW (Owner Decision 2026-12-30)`**
**Date:** `2026-12-29` *(deferred `2026-12-30`)*
**Scope:** Multi-tenant, multi-store Model C ownership transfer (**Store-level only** — not a transfer of the entire `MerchantAccount`)  
**Governance States (Unchanged):** `M0 = HOLD` · `M1 = BLOCKED` · `PRODUCTION_READINESS = BLOCKED` · **Stage 3 = PROHIBITED**

> **ADR Context & Alignment Note (`2026-12-29` reconciliation):**
> - Historical accepted records [ADR-020](../02-architecture/adr/ADR-020-Equal-Store-Ownership-Model.md) (`2026-12-26`) and [ADR-021](../02-architecture/adr/ADR-021-Merchant-Ownership-Lifecycle-and-Suspension-Policy.md) (`2026-12-26`) established equal operational `MerchantOwner` authority and last-active-owner protection.
> - [ADR-022](../02-architecture/adr/ADR-022-Founding-Owner-and-Merchant-Ownership-Governance.md) (`2026-12-29`, documentation-only) established that **Founding Owner is a `MerchantAccount`-level governance designation** (one Founding Owner per `MerchantAccount`, preserved across all `Store`s in that account; **no** Store-level Founding Owner; no `PrimaryOwner`/`SecondaryOwner` operational roles).
> - **Correction recorded (`2026-12-29`):** An earlier draft of this policy treated Founding Owner as a Store-level designation. That interpretation has been corrected: when a `Store` is transferred into an **existing `MerchantAccount`**, the destination account's existing Founding Owner remains the Founding Owner across all its `Store`s (including the transferred `Store`). If the designated new founder has no `MerchantAccount`, a new one is created and they become its account-level Founding Owner. **`DEC-TRANSFER-03`** (exact DB schema representation) remains **OPEN** pending Phase 2 approval.

---

## 1. Business Context

RetailFlow supports multi-tenant, multi-store, and multi-vertical commerce operations. An operational `Store` may contain historical business data including:
- Products and variants.
- Inventory and stock movements.
- Orders and order history.
- Customers and customer-related data.
- Store catalog associations.
- Financial and operational records.
- Audit history.

The platform must support transferring an existing `Store` from its previous merchant ownership to a new founder. The transfer operates at the **Store level**, independently of how many other `Store`s the previous `MerchantAccount` owns. It is **not** a transfer of the entire `MerchantAccount`.

---

## 2. Agreed Business Decision — Store Ownership Transfer Policy

When `PlatformAdmin` transfers an existing `Store` to a new founder:

1. The store's previous merchant ownership relationship is terminated.
2. All previous merchant memberships associated with that store must be revoked or otherwise terminated according to the approved membership lifecycle.
3. The transferred `Store` comes under the destination `MerchantAccount`'s account-level **`Founding Owner`** (if transferred to an existing account, that account's existing Founding Owner remains unchanged; if transferred to a newly created account, the new founder becomes that account's Founding Owner). No separate Store-level Founding Owner is created.
4. The new founder starts with a **clean merchant team** for that store.
5. The new founder may invite or add new merchants after the transfer.
6. Previous merchants must no longer have access to the transferred store.
7. Existing user identities must **not** be deleted.
8. The previous `MerchantAccount` must **not** be deleted merely because one of its stores was transferred.
9. The `Store` itself must **not** be deleted or recreated.
10. Historical business data must be preserved.
11. Historical actions, orders, and audit records must retain their original actors and historical attribution.
12. The transfer must be fully auditable.

### Explicitly Prohibited Outcomes
The transfer **must not**:
- Delete previous merchant user accounts.
- Delete the previous `MerchantAccount`.
- Delete and recreate the `Store`.
- Delete historical orders or customer records.
- Rewrite historical actor attribution.
- Give previous merchants residual access to the transferred store.
- Automatically transfer unrelated stores belonging to the previous `MerchantAccount`.

---

## 3. Transfer Audit Requirements (Required Facts — Not an Approved Schema)

Every transfer must preserve an auditable record containing, at minimum:
- Store identifier.
- Previous `MerchantAccount` identifier.
- New `MerchantAccount` identifier.
- Previous founding owner, where available.
- New founding owner.
- Initiating `PlatformAdmin` identity.
- Transfer reason.
- Transfer timestamp in UTC.
- Transfer outcome.
- Relevant correlation or operation identifier.

> These are required **audit facts**, not an approved database table design.

---

## 4. Architectural Distinctions

- **Store Ownership vs. User Identity:** Ownership transfer changes the business relationship of a `Store`. It does **not** delete or replace user identities.
- **Store Ownership vs. Historical Data Attribution:** Changing the current store owner must **not** rewrite historical business events or make the new founder appear as the actor of previous operations.
- **Store Ownership vs. `MerchantAccount` Ownership:** The operation transfers **one `Store` only**. Other `Store`s under the previous `MerchantAccount` remain unaffected.
- **Founding Owner vs. Merchant Owner:** `Founding Owner` is a business/governance designation whose technical representation requires further design (`DEC-TRANSFER-03`). Under `ADR-020`/`ADR-022`, all active `MerchantAccountMembershipRole.Owner` memberships retain **equal ordinary operational** merchant-management capabilities.

---

## 5. Open Design Decisions (Do Not Resolve or Implement Yet)

| Decision ID | Topic | Open Questions / Scope | Status |
|---|---|---|---|
| **`DEC-TRANSFER-01`** | Destination `MerchantAccount` | **Owner decision (`2026-12-29`):** `PlatformAdmin` can transfer an existing `Store` to an **existing `MerchantAccount`** or **create a new `MerchantAccount`** when the designated new founder does not already have one. The transferred `Store` becomes part of the destination `MerchantAccount` without affecting its other `Store`s or existing ownership relationships. | **OWNER APPROVED (2026-12-29) — TECHNICAL DESIGN PENDING** |
| **`DEC-TRANSFER-02`** | Store Data & Resource Continuity | Review ownership semantics for `StoreCatalog`, `Catalog` ownership/sharing, products/variants, inventory/stock movements, orders/history, customer profiles, financial records, and store-level configurations. *(Do not assume identical ownership semantics.)* | **OPEN** |
| **`DEC-TRANSFER-03`** | Founding Owner Representation (DB Schema) | **Scope resolved (`2026-12-29`):** Founding Owner is **`MerchantAccount`-level** (Option A — no Store-level Founding Owner; no `PrimaryOwner`/`SecondaryOwner` operational roles). **Still OPEN:** exact DB schema representation, composite FK design, and backfill policy (Phase 2). | **SCOPE RESOLVED (ACCOUNT-LEVEL) — SCHEMA PENDING PHASE 2** |
| **`DEC-TRANSFER-04`** | Subscription & Billing Continuity | Determine behavior of existing store subscription, billing history, outstanding balances, and future billing responsibility. *(Do not assume automatic transfer or reset.)* | **OPEN** |
| **`DEC-TRANSFER-05`** | Transaction & Concurrency Guarantees | Evaluate atomicity, store lifecycle locking, membership locking, concurrent merchant operations, failure recovery, audit consistency, idempotency, and authorization during transfer against the existing 7-level `AppLock` hierarchy. | **OPEN** |

---

## 6. Related Documents
- [ADR-019](../02-architecture/adr/ADR-019-ADR-018-Model-C-Amendment.md)
- [ADR-020](../02-architecture/adr/ADR-020-Equal-Store-Ownership-Model.md)
- [ADR-021](../02-architecture/adr/ADR-021-Merchant-Ownership-Lifecycle-and-Suspension-Policy.md)
- [ADR-022](../02-architecture/adr/ADR-022-Founding-Owner-and-Merchant-Ownership-Governance.md)
- [Store-Ownership-Transfer-and-Founding-Owner-Consistency-Review-DRAFT.md](../architecture-reviews/Store-Ownership-Transfer-and-Founding-Owner-Consistency-Review-DRAFT.md)
- [Feature-Code-Test-Matrix.md](../09-traceability/Feature-Code-Test-Matrix.md)
- [Production-Gaps-and-Decision-Backlog.md](../10-open-items/Production-Gaps-and-Decision-Backlog.md)
