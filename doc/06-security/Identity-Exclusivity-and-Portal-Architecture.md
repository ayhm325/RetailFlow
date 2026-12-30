# RetailFlow — Identity Exclusivity & Four-Portal Architecture

**Status:** `Draft — Pending Owner Approval of Open Decisions` (Documentation Only; **NO implementation authorized**)  
**Date:** `2026-12-30`  
**Baseline:** `feature/f01b09-invitation-security-remediation` @ `9b887c4`  
**Companion Draft ADR:** [ADR-024](../02-architecture/adr/ADR-024-Identity-Exclusivity-and-Four-Portal-Separation.md)  
**Hard Gate:** **Model C Stage 3 remains `PROHIBITED`.** `ADR-023` `OD-5` remains **`Proposed — Pending Owner Decision`**.

---

## 1. Four Application Portals & Five Identity Categories

| Portal | Permitted Category | Canonical Representation | Disallowed Categories |
|---|---|---|---|
| **Portal 1 — Platform Admin Dashboard** | `PlatformAdmin` | `AspNetUserRoles` = `PlatformAdmin` + `StoreId IS NULL` | `FoundingOwner`, `StoreManager`, `StoreStaff`, `Customer` |
| **Portal 2 — Merchant / Company Dashboard** | `FoundingOwner` | `MerchantAccountMembership(Owner)` referenced by `MerchantAccount.FoundingOwnerMembershipId` *(designation, NOT a new role enum)* | `PlatformAdmin`, `StoreManager`, `StoreStaff`, `Customer` |
| **Portal 3 — Store Management Dashboard** | `StoreManager`, `StoreStaff` *(mutually exclusive)* | `StoreMembership(StoreManager)` or `StoreMembership(StoreStaff)` + parent `MerchantAccountMembership(Member)` *(organizational FK link only)* | `PlatformAdmin`, `FoundingOwner`, `Customer` *(never both Manager & Staff)* |
| **Portal 4 — Customer Storefront** | `Customer` | `AspNetUserRoles` = `Customer` + `StoreCustomerProfile` *(distinct from guest browsing/checkout)* | `PlatformAdmin`, `FoundingOwner`, `StoreManager`, `StoreStaff` |

```mermaid
flowchart TD
  subgraph Current["Current State (9b887c4)"]
    U1["Single AspNetUsers\n(RequireUniqueEmail = false)"]
    C1["Single Cookie Scheme\n__Host-RetailFlow.Session"]
    L1["POST /api/platform/auth/login"]
    L2["POST /api/stores/{slug}/auth/login\n(Customer + MerchantOwner shared)"]
    P1["Policy: PlatformAdmin"]
    P2["Policy: MerchantPortal\n(Company + Store shared;\nCustomer passes Layer 2)"]
    P3["Policy: Customer"]
    U1 --> L1 & L2
    L1 & L2 --> C1
    C1 --> P1 & P2 & P3
  end

  subgraph Target["Target State (Proposed ADR-024)"]
    TU["Single AspNetUsers\n+ Authoritative Category SSoT (OD-PORTAL-05)"]
    TL1["Platform Login"] --> TP1["PlatformAdminPortal"]
    TL2["Company Login"] --> TP2["CompanyFoundingOwnerPortal\n(1 MerchantAccount)"]
    TL3["Store Mgmt Login"] --> TP3["StoreManagerAccess / StoreStaffAccess\n(Mutually Exclusive)"]
    TL4["Storefront Login"] --> TP4["CustomerStorefront"]
    TU --> TL1 & TL2 & TL3 & TL4
  end
```

---

## 2. System-Wide Identity Invariant Register (`I-01`–`I-08`)

| ID | Rule | Rationale | Enforcement Layers | Rejection Behavior | Required Tests |
|---|---|---|---|---|---|
| `I-01` | One `User` belongs to **exactly one** of the 5 categories | Prevents privilege blending | Category SSoT, Registration, Invitations, Auth, DB | `409` / `Forbidden`; fail closed | Classifier unit + cross-category matrix |
| `I-02` | Each category accesses **only** its designated portal | Valid session ≠ cross-portal access | Login, Auth scheme/claim, Policy, Filters | `401` / `403` | 5×4 portal-access integration + E2E |
| `I-03` | No cross-company merchant-side identity reuse (`FoundingOwner` = 1 `MerchantAccount`) | Multi-tenant isolation | Membership services, Auth handlers, DB constraints | `403` / `409`; atomic rollback | Cross-company SQL negative tests |
| `I-04` | No cross-category membership | Blocks `Customer↔Merchant`, `Manager↔Staff`, `Owner↔Manager`, `PlatformAdmin↔Any` | Registration, Invitations, Direct add, Role change, DB | `409` / `Forbidden`; DB unchanged | Negative tests for every forbidden pair |
| `I-05` | No implicit identity conversion | Prevents silent role/category switching | `AuthService`, Invitation & Membership services | Reject without mutation | DB-unchanged assertions post-reject |
| `I-06` | Mandatory server-side & trusted service-layer enforcement (`ASVS V8.3.1`) | Frontend hiding is not security | Endpoints, Policies, Services, DB | Direct DI calls fail identically to HTTP | Direct service tests (`F02`, `F05`) |
| `I-07` | Fail closed on ambiguous/conflicting state | Never select an arbitrary user/membership | Email lookup, Category SSoT, Governance context | `409 email_ambiguous` / `403` / `401` | Ambiguous duplicate-email & null-designation tests |
| `I-08` | Existing conflicts reconciled explicitly; no silent delete/convert | Preserves auditability and legitimate data | Read-only SQL audit + owner-approved runbook | Block enforcing DB migration until conflicts = 0 | Reconciliation query validation |

---

## 3. OWASP ASVS 5.0.0 Level 2 Mapping

| ASVS ID | Requirement Summary | Current Status (`9b887c4`) | Required Evidence |
|---|---|---|---|
| `V6.3.2` | Default user accounts (`root`, `admin`, `sa`) absent or disabled (L1) | Partially Verified | Confirm zero active default accounts (`SystemProvisioningActor` locked/inactive) |
| `V6.3.3` | Multi-factor authentication (or combined single-factor) required (L2; hardware for L3) | Partially Implemented | Enforce TOTP MFA on `PlatformAdmin`, `Company` (`FoundingOwner`), and Store Dashboard logins — email confirmation is **not** MFA |
| `V6.3.4` | Consistent controls across multiple auth pathways (L2) | Gap (shared store login mixes Customer & Merchant; `Company` auth parity needed) | Dedicated portal login + recovery/MFA tests with uniform lockout/rate limiting |
| `V7` | Terminate active sessions upon account disablement / revocation (L2) | Partially Implemented | Verify immediate `401`/`403` after disable, revoke, replace, or category conflict |
| `V8.1` | Authorization model documented (L2) | Proposed (`ADR-024`) | Approved `ADR-024` + portal matrix |
| `V8.2` | Function-, data-, and field-level authorization (L2) | Partially Implemented | 5×4 portal negative test matrix |
| `V8.3.1` | Trusted service-layer authorization enforcement (L1–L3) | Gap (`F02`, `F05`) | Direct DI service negative tests |
| `V8.4.1` | Cross-tenant authorization controls (L2–L3) | Strong Foundation / Verify | Cross-company reuse SQL negative tests |

---

## 4. Read-Only Conflict Inventory SQL Template (Phase 1 — No Mutations)

Run against a **read-only copy** or disposable test database only (**never** modify or access `RetailFlowProduct` without explicit authorization):

```sql
-- 1. Multiple active Owner memberships per MerchantAccount (Additional Owners / F04)
SELECT MerchantAccountId, COUNT(*) AS ActiveOwnerCount
FROM dbo.MerchantAccountMemberships
WHERE Role = 1 AND Status = 1
GROUP BY MerchantAccountId
HAVING COUNT(*) > 1;

-- 2. Single UserId associated with multiple MerchantAccounts (I-03)
SELECT UserId, COUNT(DISTINCT MerchantAccountId) AS CompanyCount
FROM dbo.MerchantAccountMemberships
WHERE Status = 1
GROUP BY UserId
HAVING COUNT(DISTINCT MerchantAccountId) > 1;

-- 3. Duplicate NormalizedEmail across AspNetUsers (OD-PORTAL-03 / F01)
SELECT NormalizedEmail, COUNT(*) AS UserCount
FROM dbo.AspNetUsers
GROUP BY NormalizedEmail
HAVING COUNT(*) > 1;

-- 4. FoundingOwner also holding a StoreMembership (I-01 / I-04)
SELECT ma.Id AS MerchantAccountId, ma.FoundingOwnerMembershipId, sm.StoreId, sm.Role
FROM dbo.MerchantAccounts ma
JOIN dbo.StoreMemberships sm
  ON sm.MerchantAccountMembershipId = ma.FoundingOwnerMembershipId
WHERE sm.Status = 1;

-- 5. Users holding both StoreManager and StoreStaff roles (I-01 / I-04)
SELECT mam.UserId, COUNT(DISTINCT sm.Role) AS DistinctStoreRoles
FROM dbo.StoreMemberships sm
JOIN dbo.MerchantAccountMemberships mam ON mam.Id = sm.MerchantAccountMembershipId
WHERE sm.Status = 1 AND mam.Status = 1
GROUP BY mam.UserId
HAVING COUNT(DISTINCT sm.Role) > 1;
```

---

## 5. Approved Target Contracts & Company Profile (`2026-12-30` / `2026-12-31`)

- **`MerchantAccount` Profile Fields:** `Name` (existing), **`Slug`** (new — required, unique index), **`LogoUrl`** (new — optional).
- **Approved 3-Tuple `MerchantInvitationPolicy`:**
  1. `Initial FoundingOwner`: `(Account, Owner, null)` — issued by active `PlatformAdmin`.
  2. `StoreManager` appointment/replacement: `(Store, Member, StoreManager)` — issued by designated active `FoundingOwner`.
  3. `StoreStaff` onboarding *(replaces Direct Add)*: `(Store, Member, StoreStaff)` — issued by active `StoreManager` of that exact `StoreId`.

## 6. Corrected Implementation Order

1. Baseline & Read-Only Conflict Inventory (`9b887c4`; CI `#52786112858` `15/15` success, `#52786113319` `3/3` runnable success)
2. Confirm remaining open decisions (`OD-PORTAL-01`..`05`, `CO-02` `SessionTickets.MerchantAccountId`, approve `ADR-024`)
3. Document & Approve Remediation Rules (backup, rollback, owner sign-off)
4. Reconcile Conflicting Records (owner-approved procedure; 0 conflicts)
5. Introduce & Enforce Database Constraints (`MerchantAccounts.Slug`/`LogoUrl`, `SessionTickets.MerchantAccountId`, SSoT schema, filtered unique indexes)
6. Implement `Company` Scope & Full Auth Lifecycle (fix `CO-01`–`CO-05`)
7. Implement `StoreStaff` Invitations & `EmailOutbox` Template Branching (fix `SS-01`–`SS-03`, `SS-06`, retire Direct Add `410 Gone`)
8. Complete Service-Layer Remediation (`F01`/`F02`/`F03`/`F05`)
9. Concurrency & Security Verification (5×4 matrix, scheme isolation, E2E, PR CI)
10. Independent Review & Formal Closure *(Model C Stage 3 remains `PROHIBITED`)*
