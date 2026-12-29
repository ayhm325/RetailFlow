# ADR-022: Founding Owner and Merchant Ownership Governance

**Status:** **Accepted — Project Owner Approved (`2026-12-29`)** *(Documentation-only decision record; **NO implementation authorized** in code, schema, migrations, or SQL scripts yet)*  
**Date:** `2026-12-29`  
**Owner / Approver:** Project Owner  
**Extends / Clarifies:** [ADR-019](./ADR-019-ADR-018-Model-C-Amendment.md), [ADR-020](./ADR-020-Equal-Store-Ownership-Model.md), [ADR-021](./ADR-021-Merchant-Ownership-Lifecycle-and-Suspension-Policy.md) *(preserves all historical records; does **not** rewrite accepted decision text)*

---

## Context

`ADR-020` (`2026-12-26`) established equal operational `MerchantOwner` accounts within a single `Store` (`AspNetUsers.StoreId + MerchantOwner`) with no Primary/Secondary Owner hierarchy. `ADR-021` (`2026-12-26`) extended that model with lifecycle rules, last-active-owner protection, suspension kinds, Fresh TOTP step-up, and `410 Gone` retirement of legacy direct owner creation.

Under Model C Stage 2 (`ADR-019`), runtime authorization transitioned to `AppUser -> MerchantAccountMembership -> StoreMembership`. Independent review (`doc/architecture-reviews/Model-C-Stage-1-2-Architecture-Transition-Proposal-DRAFT.md`) also identified **`ARCH-SEC-001`**: legacy store-scoped owner-management routes in `MerchantEndpoints.Owners.cs` sit inside the `MerchantPortal` group whose default Layer 3 filter enforces only `StoreMembershipRole.StoreStaff`, not `MerchantAccountMembershipRole.Owner` or Founding Owner governance authority.

On `2026-12-29`, the Project Owner approved the **Founding Owner** governance model to cleanly separate **equal ordinary merchant operational ownership** from **ownership membership governance authority**.

---

## Decision Drivers

- Preserve equal ordinary merchant-management capabilities across all active `Owner` memberships (`ADR-020` core intent).
- Prevent Additional Owners from unilaterally adding, revoking, or replacing other owners or the merchant's Founding Owner.
- Ensure Platform Admin intervention over the Founding Owner is explicit, authorized, validated, and audited — never unrestricted direct database modification.
- Maintain strict separation between operational store-scoped roles (`StoreManager`, `StoreStaff`) and account-level ownership governance authority.
- Preserve last-active-owner protection, tenant isolation, transactional concurrency safety, and append-only audit integrity.

---

## Options Considered

1. **Option A — All `Owner` memberships hold equal ownership-governance authority (Prior `ADR-020`/`ADR-021` state):** Rejected for the Model C multi-owner lifecycle because any Additional Owner could revoke or replace other owners, including the founding merchant owner.
2. **Option B — Introduce `PrimaryOwner` / `SecondaryOwner` operational membership roles:** Rejected because it creates a numeric/operational ownership hierarchy and grants unequal ordinary store-management privileges.
3. **Option C — Founding Owner Governance Designation separate from `MerchantAccountMembershipRole.Owner` (Selected):** Retains equal ordinary operational capabilities under `MerchantAccountMembershipRole.Owner` while assigning ownership-membership governance authority exclusively to the designated Founding Owner (and controlled Platform Admin operations).

---

## Decision

### 1. Founding Owner
The first user who establishes a `MerchantAccount` and its initial `Store` becomes its **Founding Owner**.

- Holds full merchant-level operational ownership and store-management capabilities.
- Holds exclusive authority among merchant owners to add and revoke Additional Owners and manage the ownership membership lifecycle.
- Cannot be removed or replaced by another merchant owner.
- May only be removed or replaced by an authorized `PlatformAdmin` through an explicit, controlled, validated, and audited administrative workflow.

### 2. Additional Owners
Additional Owners are users explicitly added by the Founding Owner.

- Hold the **exact same ordinary merchant-management capabilities** as the Founding Owner (`manage store`, `products/catalog`, `orders`, `store settings`, and all ordinary operations granted to an active `Owner` membership).
- **Cannot:** add another owner, revoke another owner's membership, remove or replace the Founding Owner, transfer the Founding Owner designation to themselves, or modify ownership-governance metadata.
- Must receive **`403 Forbidden`** when attempting ownership-governance operations.

### 3. Ownership Permission Matrix

| Capability | Founding Owner | Additional Owner | Platform Admin |
|---|---|---|---|
| Manage store | Yes | Yes | Administrative authority |
| Manage products and catalog | Yes | Yes | Administrative authority |
| Manage orders | Yes | Yes | Administrative authority |
| Manage store settings | Yes | Yes | Administrative authority |
| Add Additional Owner | Yes | No | Not defined by this ADR — requires a separate Platform Admin policy decision. |
| Revoke Additional Owner | Yes | No | Not defined by this ADR — requires a separate Platform Admin policy decision. |
| View Owners *(read-only)* | Yes | Pending separate owner decision *(not restricted by this ADR)* | Administrative authority *(existing policy)* |
| View Owner Invitations *(read-only)* | Yes | Pending separate owner decision *(not restricted by this ADR)* | Administrative authority *(existing policy)* |
| Remove Founding Owner | No | No | Yes *(must not leave an active account without a valid Founding Owner)* |
| Replace Founding Owner | No | No | Yes *(atomic operation)* |
| Change Founding Owner designation | No | No | Yes, through controlled operation |

> **Important:** `PlatformAdmin` authority must **not** be interpreted as unrestricted direct database modification. Administrative operations must be explicit, authorized, validated, and audited.

### 4. Critical Architectural Distinction
The platform strictly separates two independent concepts:
- **A. Merchant Operational Ownership (`MerchantAccountMembershipRole.Owner`):** All active `Owner` memberships have equal ordinary merchant-management capabilities.
- **B. Ownership Governance Authority (Founding Owner designation):** A governance attribute determining who may manage Additional Owner memberships. It is **not** a higher operational `Owner` role.

**Prohibited constructs:** `PrimaryOwner` as a merchant membership role, `SecondaryOwner` as a merchant membership role, numeric ownership hierarchy, creation-order-based operational privileges, and reduced ordinary store-management capabilities for Additional Owners.

### 5. Mandatory Governance Invariants
1. Every active `MerchantAccount` must retain **exactly one valid Founding Owner**, unless an explicitly approved transitional state is separately documented.
2. The Founding Owner must have an active `MerchantAccountMembership` with role `Owner`.
3. An Additional Owner must have an active `MerchantAccountMembership` with role `Owner`.
4. Only the Founding Owner may add or revoke Additional Owners (among merchant owners).
5. Additional Owners cannot revoke, replace, or modify the Founding Owner designation.
6. `PlatformAdmin` may remove or replace the Founding Owner only through a controlled, explicitly authorized, validated, and audited administrative workflow:
   - Replacing the Founding Owner must be **atomic**.
   - Removal without replacement must **not** leave an active `MerchantAccount` without a valid Founding Owner.
   - Any account closure or transitional exception must be separately specified and is **not** invented by this ADR.
7. A `MerchantAccount` must never lose its last active `Owner`.
8. Revoking an Additional Owner must not affect other owners or their memberships.
9. Ownership changes must be transactional and concurrency-safe.
10. Every ownership-governance change must produce an auditable record identifying the actor, target, operation, timestamp, and reason where required.
11. Authorization must be enforced server-side, not only in the frontend.
12. `StoreManager` and `StoreStaff` remain operational store-scoped roles and do **not** acquire merchant ownership-governance authority.

---

## Target Domain & Authorization Implications (Pending Implementation Approval)

### Conceptual Domain Representation (Schema Choice Pending Approval)
Possible representations (none authorized for migration yet):
- **Candidate 1:** Nullable `FoundingOwnerMembershipId` reference on `MerchantAccount` backed by an exact same-account composite FK `(Id, FoundingOwnerMembershipId) -> MerchantAccountMemberships(MerchantAccountId, Id)` (exact column/key constraints and transitional backfill state require separate schema design approval).
- **Candidate 2:** Equivalent explicit designation constraint enforcing uniqueness per `MerchantAccount` and active `Owner` role membership.

Key integrity requirements for whichever schema is later approved:
- At most one Founding Owner designation per `MerchantAccount` (and exactly one for active accounts outside documented transitional states).
- Designated membership belongs to the **same `MerchantAccount`** and has active `Owner` role.
- Replacement/removal transactions update designation and membership atomically under canonical `AppLock` ordering (`L2` `MerchantAccountOwnerSet` before `L3` `MerchantAccountMembership`).

### Authorization Separation
- **Operational merchant endpoints:** Active `Owner` (and appropriately scoped `StoreManager`/`StoreStaff`) retain equal ordinary capabilities.
- **Read-only visibility vs. mutating governance operations (separated):**
  - **Mutating governance operations** (`Invite Additional Owner`, `Revoke Additional Owner`): Exclusively Founding Owner among merchant owners; Additional Owners must receive **`403 Forbidden`**.
  - **Read-only visibility** (`View Owners`, `View Owner Invitations`): This ADR does **not** expand the approved exclusive Founding Owner authority to restrict read-only visibility. Where Additional Owner visibility remains undecided, it is recorded as a **separate pending owner decision** (and does **not** weaken existing security requirements or close `ARCH-SEC-001`).
- **Ownership governance endpoints:** Server-side authorization must validate (a) authenticated actor, (b) actor's active membership, (c) target `MerchantAccount` resource, (d) actor's Founding Owner designation for governance operations, and (e) target membership belongs to the same `MerchantAccount`. Do **not** rely solely on `StoreMembershipRole`.

---

## Supersession & Historical Preservation Scope

- **Superseded (governance-authority scope only):** Statements in `ADR-020` and `ADR-021` implying that all active `MerchantOwner` accounts hold equal *ownership-management / governance* authority (adding/revoking other owners) are superseded for Model C Stage 2+ by this `ADR-022`.
- **Preserved intact:**
  - `ADR-020`: Equal *operational* ownership capabilities, zero `PrimaryOwner`/`SecondaryOwner` role hierarchy, no `StoreOwnerships` table, no `PrimaryOwnerUserId` column.
  - `ADR-021`: Last-active-owner protection, transactional locking, `Temporary`/`Security`/`LegacyUnknown` suspension kinds, Fresh TOTP step-up requirements, and `410 Gone` retirement of legacy direct owner creation.
  - `ADR-019`: Model C membership hierarchy (`AppUser -> MerchantAccountMembership -> StoreMembership`) and `StoreCustomerProfile`.

---

## Consequences & Risks

- **Positive:** Protects the Founding Owner from lateral takeover by Additional Owners while keeping day-to-day store management strictly equal across all active `Owner` memberships.
- **Open Implementation Gap (`ARCH-SEC-001`):** Legacy `MerchantEndpoints.Owners.cs` routes currently sit under `MerchantPortal` (`StoreStaff` minimum) without Founding Owner enforcement. **Remains OPEN** until implemented, tested, and verified in CI.
- **Migration / Schema Risk (Backfill Policy):** Existing Stage 1/2 databases do not yet carry a Founding Owner designation column/constraint.
  - Existing membership **creation order is NOT sufficient evidence** to identify the Founding Owner.
  - **No automatic oldest-membership backfill is authorized.**
  - Existing `MerchantAccount`s requiring designation must follow a **separately approved backfill policy**.
  - Schema and migration implementation remain **unauthorized**.
- **Pending Related Decisions:** `SystemProvisioningActor` migration (Option B in [Model-C-Stage-1-2-Architecture-Transition-Proposal-DRAFT.md](../../architecture-reviews/Model-C-Stage-1-2-Architecture-Transition-Proposal-DRAFT.md)) remains pending separate approval.

---

## Evidence & Verification

- **Current Status:** `Documented Decision` — **NO code, test, migration, or SQL script changes are authorized by this ADR alone.**
- `RELATED_DOC:` [Model-C-Stage-1-2-Architecture-Transition-Proposal-DRAFT.md](../../architecture-reviews/Model-C-Stage-1-2-Architecture-Transition-Proposal-DRAFT.md) (`ARCH-SEC-001`), [ADR-020](./ADR-020-Equal-Store-Ownership-Model.md), [ADR-021](./ADR-021-Merchant-Ownership-Lifecycle-and-Suspension-Policy.md), [ADR-019](./ADR-019-ADR-018-Model-C-Amendment.md).
- `GOVERNANCE:` `M0 = HOLD`, `M1 = BLOCKED`, `PRODUCTION_READINESS = BLOCKED`, **Stage 3 = PROHIBITED**.
