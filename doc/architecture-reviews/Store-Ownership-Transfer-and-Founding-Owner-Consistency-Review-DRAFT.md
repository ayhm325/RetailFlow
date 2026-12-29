# Store Ownership Transfer & Founding Owner Governance Consistency Review

**Status:** `DRAFT — READY FOR PROJECT OWNER ARCHITECTURE REVIEW — NO IMPLEMENTATION AUTHORIZED`  
**Date:** `2026-12-29`  
**Branch:** `feature/model-c-stage-2-identity-tenant-isolation`  
**Inspected HEAD:** `08ca2492e38f783db02d0c08d230ef89da2d4a7d`  
**Governance States (Unchanged):** `M0 = HOLD` · `M1 = BLOCKED` · `PRODUCTION_READINESS = BLOCKED` · **Stage 3 = PROHIBITED**

---

## Deliverable 1 — Architecture Findings Report

### Confirmed Current Repository Reality (Verified from Source)
1. **No `Catalog` / `StoreCatalog` tables exist yet** in `src/` (planned for Stage 3A/3B; verified via `git grep`). All current commerce tables (`Products`, `Orders`, `OrderItems`, `StoreSettings`, `Categories`, `Brands`, `DeliveryZones`, `InventoryItems`, `StoreCustomerProfiles`) are **`StoreId`-scoped**.
2. **`Stores.MerchantAccountId` is referenced by composite FKs** in Stage 2:
   - `StoreMemberships(MerchantAccountId, StoreId) -> Stores(MerchantAccountId, Id)` (`StoreMembershipConfiguration.cs:69`)
   - `StoreMemberships(MerchantAccountId, MerchantAccountMembershipId) -> MerchantAccountMemberships(MerchantAccountId, Id)` (`StoreMembershipConfiguration.cs:76`)
   - `MerchantInvitations(TargetMerchantAccountId, StoreId) -> Stores(MerchantAccountId, Id)` (`MerchantInvitationConfiguration.cs:136`)
3. **Immutability & no-delete triggers** (`20261228174755_AddStage2IdentityAndTenantIsolation.cs:398–476`):
   - `TR_MerchantAccountMemberships_PreventIdentityUpdate` (`THROW 52100`)
   - `TR_StoreMemberships_PreventIdentityUpdate` (`THROW 52101`) — **prevents mutating `MerchantAccountId` on existing `StoreMemberships` rows.**
   - `TR_MerchantAccountMemberships_PreventDelete` (`THROW 52102`) & `TR_StoreMemberships_PreventDelete` (`THROW 52103`) — **prevents hard deleting memberships.**

### Identified Inconsistencies
1. **Scope Mismatch (`ADR-022` vs. Store Ownership Transfer Policy):**
   - `ADR-022` defines **Founding Owner** as *"the first user who establishes a `MerchantAccount` and its initial `Store`"* (**account-level**).
   - `Store-Ownership-Transfer-Policy.md` requires *"the new founder becomes the store's `Founding Owner`"* (**store-level**) while transferring **one `Store` only** without touching other stores in the previous `MerchantAccount`.
2. **Composite FK / Immutability Collision on `Stores.MerchantAccountId` Re-parenting:**
   - Moving an existing `Store` from `MerchantAccount A` to `MerchantAccount B` updates `Stores.MerchantAccountId`. Because `StoreMemberships` and `MerchantInvitations` hold composite FKs on `(MerchantAccountId, StoreId)` **and** `TR_StoreMemberships_PreventIdentityUpdate` blocks changing `MerchantAccountId`, a naive `UPDATE Stores SET MerchantAccountId = B` **fails referential integrity** unless historical rows are decoupled from the mutable `Stores.MerchantAccountId` pointer (e.g., via a future schema decision approved by the Owner).
3. **Membership Lifecycle Rule Verified:** Revoking a user's `StoreMembership` for the transferred store does **not** revoke their `MerchantAccountMembership`, so they retain access to unrelated stores under the previous `MerchantAccount` — matching Stage 2's partial-revocation architecture (`WP-02-07` / `WP-02-09`).

---

## Deliverable 2 — Founding Owner Scope Recommendation (`Options A / B / C`)

| Dimension | Option A: Account-Level Only (`MerchantAccount`) | Option B: Store-Level Only (`Store`) | Option C: Separate Account-Level & Store-Level |
|---|---|---|---|
| **Single-store transfer** | **Breaks** when transferring 1 of 2+ stores into an *existing* `MerchantAccount` (the destination account already has a Founding Owner!). | **Works cleanly** — every `Store` has its own `Founding Owner`, regardless of whether it moves to a new or existing `MerchantAccount`. | **Works**, but models two distinct designations (`AccountFounder` + `StoreFounder`). |
| **Multi-store clarity** | Simple when 1 account = 1 founder for all stores. | Clear per-store responsibility; allows different founders per store in the same account. | Highest expressiveness, highest governance & UI complexity. |
| **Schema & concurrency cost** | Lowest (single reference on `MerchantAccount`). | Low–Medium (single reference on `Store`). | Highest (two designations + interaction rules when they disagree). |
| **Interaction with `ADR-022`** | Matches literal wording of `ADR-022` §1 (*"establishes a `MerchantAccount` and its initial `Store`"*). | Requires a short clarifying amendment to `ADR-022` separating account establishment from per-store Founding Owner. | Requires amending `ADR-022` to define both concepts and precedence. |

### Architectural Impact of Approved `DEC-TRANSFER-01` (`2026-12-29`)
- **Owner-approved `DEC-TRANSFER-01`:** `PlatformAdmin` can transfer an existing `Store` to an **existing `MerchantAccount`** or **create a new `MerchantAccount`** when the designated new founder does not already have one. The transferred `Store` becomes part of the destination `MerchantAccount` without affecting its other `Store`s or existing ownership relationships.
- **Direct consequence on Options A / B / C:**
  - **Option A (Account-level Founding Owner only) is eliminated** for the approved transfer-to-existing-account flow because the destination `MerchantAccount` may already have a distinct Founding Owner and unrelated `Store`s.
  - **Option B (Store-level Founding Owner)** or **Option C (separate `MerchantAccount` Founding Owner & `Store` Founding Owner)** is now required for **`DEC-TRANSFER-03`** (remains **`OPEN`** pending Project Owner decision).

---

## Deliverable 3 — Store Resource Continuity Matrix (Verified Against Current `src/`)

| Resource | Current Owner / Scope (Source Evidence) | Transfer Behavior (If Store Moves) | Data Migration / Re-parenting Needed? | Risks |
|---|---|---|---|---|
| `Stores` | `MerchantAccountId` (`StoreConfiguration.cs:41`) | Retain `Store.Id`; update ownership pointer only via approved design | Composite FK conflict with existing `StoreMemberships`/`MerchantInvitations` | **High** (trigger `52101` + FK restrict) |
| `StoreMemberships` | `(MerchantAccountId, StoreId)` (`StoreMembershipConfiguration.cs:69`) | Revoke old store memberships; keep rows intact | **Yes** — composite FK conflict if `Stores.MerchantAccountId` changes | **High** (`52101`/`52103` triggers) |
| `MerchantAccountMemberships` | `MerchantAccountId` (`MerchantAccountMembershipConfiguration.cs:70`) | **Preserve** for previous account (other stores unaffected) | None | Low |
| `MerchantInvitations` | `(TargetMerchantAccountId, StoreId)` (`MerchantInvitationConfiguration.cs:136`) | Revoke pending store invitations on transfer | **Yes** — composite FK conflict if `Stores.MerchantAccountId` changes | **High** |
| `Products` / `ProductVariants` | `StoreId` (`ProductConfiguration.cs:83`) | Stay with `Store.Id` | None in Stage 2 (re-evaluate when Stage 3 `Catalog` arrives) | Medium (future `Catalog` coupling) |
| `Categories` / `Brands` / `DeliveryZones` | `StoreId` | Stay with `Store.Id` | None in Stage 2 | Low (future `Brand` moves to `MerchantAccount`) |
| `InventoryItems` / `InventoryAdjustments` | `StoreId` | Stay with `Store.Id` | None | Low |
| `Orders` / `OrderItems` / `OrderStatusHistories` | `StoreId` (`OrderConfiguration.cs:75`) | Preserve intact with original actors | None | Low (must never rewrite actors) |
| `StoreCustomerProfiles` | `StoreId` | Preserve intact | None | Low |
| `StoreSettings` | `StoreId` | Preserve intact | None | Low |
| `StoreCatalog` / `Catalog` | **Does NOT exist in `src/` yet** (Stage 3A/3B) | N/A today; must be designed before Stage 3 | N/A today | Future coupling |
| `MembershipAuditLogs` | `MerchantAccountId` / nullable `StoreId` | Append-only; preserve original rows | **Yes** (check FK behavior on re-parenting) | Medium |

---

## Deliverable 4 — Decision Register Review (`DEC-TRANSFER-01`..`05`)

All 5 decisions remain **`OPEN`** pending Project Owner review:
- **`DEC-TRANSFER-01` (Destination `MerchantAccount`):** **`OWNER APPROVED (2026-12-29) — TECHNICAL DESIGN PENDING`** — `PlatformAdmin` may transfer to an existing `MerchantAccount` or create a new one when the new founder lacks one; destination account's other `Store`s and existing ownership relationships remain unaffected.
- **`DEC-TRANSFER-02` (Resource Continuity):** Technical evidence captured above; future Stage 3 `Catalog` sharing rules require design before Stage 3.
- **`DEC-TRANSFER-03` (Founding Owner Representation):** *Owner decision required* — choose **Option B** or **Option C** (Option A eliminated by `DEC-TRANSFER-01`), plus backfill policy (no oldest-membership auto-backfill).
- **`DEC-TRANSFER-04` (Subscription & Billing Continuity):** *Owner business decision required* (not defined in current schema).
- **`DEC-TRANSFER-05` (Transaction & Concurrency):** Technical design pending; must address `TR_StoreMemberships_PreventIdentityUpdate` (`52101`), composite FK re-parenting on `Stores.MerchantAccountId`, and canonical 7-level `AppLock` order (locking both old and new `MerchantAccount` IDs in deterministic sorted order to prevent deadlocks).

---

## Deliverable 5 — ADR Consistency Proposal

- **Do NOT modify `ADR-020` or `ADR-021`.**
- **Keep `ADR-022` intact** until `DEC-TRANSFER-01` and `DEC-TRANSFER-03` are decided.
- If the Owner approves **Option A + new `MerchantAccount` per transfer**, only a minimal clarifying note referencing `Store-Ownership-Transfer-Policy.md` is needed.
- If the Owner approves **Option B or C**, author a small amendment ADR clarifying account-level vs. store-level Founding Owner.

**`READY FOR PROJECT OWNER ARCHITECTURE REVIEW — NO IMPLEMENTATION AUTHORIZED`**
