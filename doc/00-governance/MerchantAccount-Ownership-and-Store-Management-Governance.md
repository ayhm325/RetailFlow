# MerchantAccount Ownership & Store-Level Management Governance Policy

**Status:** **Owner Approved (4-Level Business Policy — `2026-12-30`) — Documentation Only (NO Implementation Authorized)**  
**Date:** `2026-12-30`  
**Owner / Approver:** Project Owner  
**Preserves:** [ADR-019](../02-architecture/adr/ADR-019-ADR-018-Model-C-Amendment.md), [ADR-020](../02-architecture/adr/ADR-020-Equal-Store-Ownership-Model.md), [ADR-021](../02-architecture/adr/ADR-021-Merchant-Ownership-Lifecycle-and-Suspension-Policy.md), [ADR-022](../02-architecture/adr/ADR-022-Founding-Owner-and-Merchant-Ownership-Governance.md), [ADR-023](../02-architecture/adr/ADR-023-F01-Service-Layer-Actor-Authorization-and-Governance-Boundaries.md)  
**Governance States (Unchanged):** `M0 = HOLD` · `M1 = BLOCKED` · `PRODUCTION_READINESS = BLOCKED` · **Stage 3 = PROHIBITED**

> **Scope note:** This policy is **documentation only**. It does **not** authorize application code, EF Core models, migrations, database changes, UI changes, tests, CI workflows, commits, or pushes.

---

## 1. Conceptual Separation Model

```text
MerchantAccount — Parent Business Boundary
|
|-- Founding Owner  (business/UI alias: "Prime Owner")
|   |-- Creates new Store under the MerchantAccount (subject to Platform Admin approval)
|   |-- Appoints / replaces StoreManager for Store 1
|   |-- Appoints / replaces StoreManager for Store 2
|   |-- Appoints / replaces StoreManager for Store 3
|
|-- Store 1 (Electronics)
|   |-- StoreManager  (one designated active StoreManager per Store)
|   |-- StoreStaff
|
|-- Store 2 (Clothing)
|   |-- StoreManager
|   |-- StoreStaff
|
|-- Store 3 (Furniture)
    |-- StoreManager
    |-- StoreStaff

Platform Admin (Platform Governance)
|-- Create MerchantAccount
|-- Designate initial Founding Owner
|-- Approve Store created by the parent MerchantAccount (required before activation)
|-- Suspend Store
|-- Reactivate Store
```

**Core boundaries:**
- **`MerchantAccount` ownership governance:** Account-level (`MerchantAccount.FoundingOwnerMembershipId`).
- **`StoreManager` and `StoreStaff`:** Store-level operational roles (`StoreMembershipRole`). Each `Store` has its own independent management team.
- **`Founding Owner`:** Appoints and replaces the `StoreManager` for each `Store` belonging to the `MerchantAccount`, without automatically becoming `StoreManager`.
- **`StoreManager`:** Manages `StoreStaff` within their assigned `Store` only.
- **`Platform Admin`:** Platform governance and `Store` lifecycle (`Suspend` / `Reactivate`), separate from merchant-side interactive membership services (`OD-1`).

---

## 2. Owner-Approved Business Rules

### 2.1 `MerchantAccount` — Parent Business Entity
- `MerchantAccount` is the parent commercial, organizational, and ownership-governance boundary that can contain multiple `Store`s.
- It is **not** a user and **not** an individual `Store`.

### 2.2 `Founding Owner` (`Prime Owner` alias) — Single Company Owner
- **Canonical domain term:** **`Founding Owner`**.
- **Business/UI alias:** **`Prime Owner`** (alias only; never a domain role, enum value, or column name).
- Represented by the existing `MerchantAccountMembershipRole.Owner` membership referenced by `MerchantAccount.FoundingOwnerMembershipId` (governance designation, **not** a separate membership role).
- Prohibited role constructs: `PrimeOwner`, `PrimaryOwner`, `SecondaryOwner`.
- **4-Level Model Simplification (`2026-12-30`, Owner Approved):** The active target model has **exactly one `Founding Owner` per `MerchantAccount`** and does **not** include `Additional Owners` at the `MerchantAccount` level. Store-level administrative team members are **`StoreStaff`** headed by each `Store`'s **`StoreManager`**. *(Amends `ADR-022`'s `Additional Owner` concept for the target product model; historical `ADR-022` text and existing multi-`Owner` code/schema remain untouched until a separately approved implementation task.)*
- `Platform Admin` creates the `MerchantAccount` and designates its initial `Founding Owner` through a controlled Platform Governance workflow.
- Creates new `Store`s under that `MerchantAccount` (**pending `Platform Admin` approval** before activation).
- Appoints and replaces the `StoreManager` for each `Store` belonging to that `MerchantAccount`.
- Does **not** automatically become `StoreManager`.

### 2.3 `StoreManager` — Store-Level Manager
- Each `Store` has its own independent management team and **one designated active `StoreManager`**.
- Appointed and replaced by the parent `MerchantAccount`'s `Founding Owner`.
- Holds full ordinary operational capabilities within the assigned `Store`'s Merchant Dashboard.
- Can add and remove `StoreStaff` belonging to that `Store`.
- Cannot appoint or replace the `StoreManager` through ordinary team-management operations.
- Cannot manage teams belonging to other `Store`s without separate authorization.

### 2.4 `StoreStaff` — Store-Level Staff
- Holds the **same ordinary day-to-day `Store` operational capabilities** as `StoreManager` (applicable catalog, products, orders, inventory, and settings operations in the assigned `Store`).
- Cannot add or remove team members.
- Cannot appoint or replace the `StoreManager`.
- Cannot manage memberships or teams belonging to other `Store`s.
- The primary difference between `StoreManager` and `StoreStaff` is **team-management authority**, not ordinary operational capability.

### 2.5 `Platform Admin` — Platform Governance & Store Lifecycle
- Creates the parent `MerchantAccount` and designates its initial `Founding Owner`.
- **Approves** `Store`s created by the parent `MerchantAccount`'s `Founding Owner` before they become active for operational use.
- May **suspend** and **reactivate** an entire `Store` through a controlled, authorized, reason-attributed, and audited administrative workflow.
- **When a `Store` is suspended:**
  1. The `Store` becomes unavailable for ordinary operational use.
  2. Access to its operational resources is denied to all its members while suspended.
  3. Existing `Store` memberships are **preserved** (no mass deletion).
  4. User accounts are **not** globally disabled.
  5. Memberships in other `Store`s remain unaffected.
  6. Sibling `Store`s under the same `MerchantAccount` remain unaffected.
  7. Suspending one `Store` must **not** automatically suspend its parent `MerchantAccount` or sibling `Store`s.
- **When a `Store` is reactivated:** Access is restored only to members whose memberships and authorization requirements remain valid.
- Platform-level governance remains separate from merchant-side interactive membership services (`OD-1` — Owner Approved).

---

## 3. Canonical 4-Level Permission Matrix

> `Additional Owner` is **retired from the active target product model (`2026-12-30`)**. Historical `ADR-022` rules remain preserved only for traceability and existing code compatibility until a separately approved implementation change.

| Capability | Platform Admin | Founding Owner (`Prime Owner`) | StoreManager | StoreStaff (Admin Staff) |
|---|---|---|---|---|
| Create `MerchantAccount` | Yes *(controlled workflow)* | No | No | No |
| Designate initial `Founding Owner` | Yes *(controlled workflow)* | No | No | No |
| Replace `Founding Owner` | Yes *(atomic, MFA + reason + audit; `ADR-022`)* | No | No | No |
| Create `Store` (under own `MerchantAccount`) | No *(reviews & approves)* | Yes *(starts pending approval)* | No | No |
| Approve `Store` (activate for operations) | Yes *(controlled, audited)* | No | No | No |
| Suspend / Reactivate `Store` | Yes *(controlled, reason + audit)* | No | No | No |
| Appoint / Replace `StoreManager` | No generic privilege | Yes *(within own `MerchantAccount`)* | No | No |
| Add / Remove `StoreStaff` (assigned `Store`) | No generic privilege | Yes *(if authorized in own account)* | Yes *(assigned `Store` only)* | No |
| Suspend / Reactivate `StoreStaff` | No generic privilege | Yes | **Pending (`PD-STM-02`)** | No |
| Change `StoreStaff` role | No generic privilege | Yes | **Pending (`PD-STM-03`)** | No |
| Self-target via team-management ops | No | Blocked for `Owner` designation | **Pending (`PD-STM-04`; currently blocked in code)** | No |
| Ordinary `Store` operations (catalog, products, orders, inventory, settings) | Administrative authority | Full *(per assigned access)* | Full *(assigned `Store`)* | Full *(assigned `Store`)* |

---

## 3.5 Three-Dashboard Boundary Architecture (Approved Target Model — Documentation Only)

| Dashboard | Audience | Primary Scope | Current Repository Status |
|---|---|---|---|
| **Platform Admin Dashboard** | `Platform Admin` | Create `MerchantAccount`, designate initial / replace `Founding Owner`, approve newly created `Store`s, suspend / reactivate entire `Store`s | Exists for `Store` operations; `MerchantAccount` & `Founding Owner` endpoints/UI remain deferred |
| **Company (`MerchantAccount`) Dashboard** | `Founding Owner` (`Prime Owner`) | View all `Store`s and their statuses (`Pending Approval` / `Active` / `Suspended`), create new `Store`s (pending `Platform Admin` approval), appoint / replace `StoreManager` per `Store` | **Not Implemented (UI)**; backend foundation partially exists at `/api/merchant-accounts/{merchantAccountId}` (`A-001`–`A-008`) |
| **Store Merchant Dashboard** | `StoreManager`, `StoreStaff` *(and `Owner`s when accessing a specific `Store`)* | Day-to-day `Store` operations (catalog, products, orders, inventory, settings) and `StoreStaff` add/remove (`StoreManager` in assigned `Store` only) | Exists (`web/src/features/merchant/`) |

> Frontend visibility is strictly a UX separation, **never** an authorization boundary. Every dashboard operation must be enforced server-side against the authenticated actor, target `MerchantAccount`/`Store`, active membership status, and role.

---

## 4. Technical & Security Principles (Technical Guidance — Separate from Business Rules)

- **Least privilege & deny by default:** Every endpoint and application service denies access unless an explicit grant applies.
- **Resource-based, server-side authorization:** Validate authenticated actor, target `MerchantAccount` / `Store`, active membership status, and role on every request. Frontend visibility is never an authorization boundary.
- **Tenant and `Store` isolation:** Cross-account and cross-store access fail closed.
- **Explicit attribution & auditability:** Privileged governance actions capture actor, target, operation, timestamp (UTC), and reason.
- **Transactional consistency:** Multi-step state changes run inside explicit transactions with canonical SQL Server `AppLock` ordering (`L1 -> L2 -> L2b -> L3 -> L4 -> L5 -> L6`).

**Official References:**
- [ASP.NET Core 10 Authorization Introduction](https://learn.microsoft.com/en-us/aspnet/core/security/authorization/introduction?view=aspnetcore-10.0)
- [ASP.NET Core 10 Resource-Based Authorization](https://learn.microsoft.com/en-us/aspnet/core/security/authorization/resource-based?view=aspnetcore-10.0)
- [ASP.NET Core 10 Policy-Based Authorization](https://learn.microsoft.com/en-us/aspnet/core/security/authorization/policies?view=aspnetcore-10.0)
- [EF Core Transactions](https://learn.microsoft.com/en-us/ef/core/saving/transactions)
- [SQL Server `sys.sp_getapplock`](https://learn.microsoft.com/en-us/sql/relational-databases/system-stored-procedures/sp-getapplock-transact-sql?view=sql-server-ver17)
- [OWASP Authorization Cheat Sheet](https://cheatsheetseries.owasp.org/cheatsheets/Authorization_Cheat_Sheet.html)
- [OWASP Authorization Patterns Cheat Sheet](https://cheatsheetseries.owasp.org/cheatsheets/Authorization_Patterns_Cheat_Sheet.html)

---

## 5. Implementation Alignment Snapshot (`2026-12-30` — Local Verification Complete, CI Pending)

| Behavior | Current Repository Status | Evidence / Gap |
|---|---|---|
| `MerchantAccountMembershipRole.Owner` + `MerchantAccount.FoundingOwnerMembershipId` (no `PrimaryOwner`/`SecondaryOwner` roles) | **Implemented & Locally Verified** | `src/RetailFlow.Domain/Stores/MerchantAccount.cs` (incl. `Rename`), migration `20261229122316` |
| `StoreMembershipRole` (`StoreManager = 1`, `StoreStaff = 2`) | **Implemented & Locally Verified** | `src/RetailFlow.Domain/Identity/MembershipEnums.cs:17-20` |
| `Platform Admin` separated from merchant-only interactive membership services (`OD-1`) | **Implemented & Locally Verified** | `MerchantGovernanceAuthorization.ResolveInteractiveActor` rejects `ActorKind.PlatformAdmin` |
| `Platform Admin` creates `MerchantAccount` (default `Company-XXXXXX`), designates/replaces `Founding Owner`, sends `EmailOutbox` account-scoped invitation if email is new, and suspends/reactivates account or store | **Implemented & Locally Verified (CI Pending)** | `PlatformMerchantAccountService.cs`, `PlatformAdminEndpoints.MerchantAccounts.cs`, `EmailOutboxProcessor.cs`, `MerchantAccountInvitationService.cs` (`PlatformMerchantAccountGovernanceTests` + `CompanyManagementGovernanceTests` + `Stage2AuthzRemediationPhase1Tests` `13/13` passed) |
| `Founding Owner` renames company, creates `Store` (`PendingApproval`) & `Platform Admin` approves it | **Implemented & Locally Verified (CI Pending)** | `CompanyManagementService.cs`, `MerchantAccountEndpoints.Company.cs` (`GET /overview`, `PATCH /`, `POST /stores`) |
| Single designated active `StoreManager` per `Store` invariant (atomic replace, no silent revoked reactivation) | **Implemented & Locally Verified (CI Pending)** | `CompanyManagementService.AppointOrReplaceStoreManagerAsync`, `POST /api/merchant-accounts/{id}/stores/{storeId}/store-manager` |
| `StoreManager` adds / removes / suspends / reactivates `StoreStaff` in assigned `Store` only (`Store Team` page) | **Implemented & Locally Verified (CI Pending)** | `MerchantEndpoints.Team.cs` (`/api/stores/{slug}/merchant/team`, `POST /staff`, `POST /staff/{id}/remove`, `POST /staff/{id}/suspend`, `POST /staff/{id}/reactivate`), `MerchantTeamSection.tsx`, `MerchantTeamSection.test.tsx` (`2/2` passed); mutating actions hidden for `StoreStaff` and gated by `RequireStoreManagerEndpointFilter` |
| Company Dashboard (`/company/:merchantAccountId`) | **Implemented & Locally Verified (CI Pending)** | `CompanyDashboardPage.tsx` (persisted `GET /overview`, 4 KPI cards, store list w/ direct `/s/{slug}/merchant/overview` link, member/store dropdowns in `CompanyStoreManagerCard.tsx`); `CompanyDashboardPage.test.tsx` (`3/3` passed) |
| Platform Admin Dashboard (`/platform`) aligned to 4-level model | **Implemented & Locally Verified (CI Pending)** | `PlatformAdminCompaniesCard.tsx`, `PlatformAdminNavBar.tsx` (removed direct Store Provisioning), `PlatformAdminOverviewMetrics.tsx` (4 clickable KPI cards + Pending Approval banner), `PlatformAdminStoreDirectoryCard.tsx` (company filter), `PlatformAdminAuthCard.tsx` & `PlatformAdminStoreInvitationsCard.tsx` copy updated; `PlatformAdminPage.test.tsx` (`6/6` passed) |
| `Store` / `MerchantAccount` suspension blocks child store access without deleting memberships or disabling global users | **Implemented & Locally Verified** | `MerchantAuthorizationHandlers.cs` enforces `AccountStatus == MerchantAccountStatus.Active` |
| Multi-role user support (`PlatformAdmin` + `Founding Owner`, `Founding Owner` + explicit `StoreManager`/`StoreStaff`, multi-company / multi-store) | **Confirmed in Code** | Layers are independent (`AspNetRoles` vs. `MerchantAccountMembership` vs. `StoreMembership`); one `StoreMembership` per `(StoreId, MerchantAccountMembershipId)` |
| Live Browser E2E against restarted API + CI run | **Not Yet Run** | Local `dotnet build -c Release` (`0W/0E`), `npm run typecheck`, targeted Vitest, and `npm run build` passed; live E2E and pushed branch CI pending |

---

## 6. Owner Decisions Register (Updated `2026-12-30`)

| ID | Question | Status |
|---|---|---|
| `PD-STM-01` | Whether `Additional Owners` can appoint or replace `StoreManager`s | **Retired / N/A (`2026-12-30` — no `Additional Owner` in 4-level model)** |
| `PD-STM-02` | Whether `StoreManager` can suspend / reactivate `StoreStaff` | **Owner Approved (`2026-12-30`) & Implemented** — `StoreManager` adds, removes, suspends, and reactivates `StoreStaff` in their assigned `Store`. |
| `PD-STM-03` | Whether `StoreManager` can change `StoreStaff` roles | **Owner Approved (`2026-12-30`)** — No sub-roles exist today; `StoreManager` would hold authority if introduced later. |
| `PD-STM-04` | Whether `StoreManager` can target themselves through team-management operations | **Owner Approved (`2026-12-30`) & Enforced** — **No.** Self-remove/suspend/reactivate is forbidden; only the company owner (`Founding Owner`) replaces a `StoreManager`. |
| `PD-STM-05` | What happens to `StoreStaff` when the `StoreManager` is suspended or removed | **Owner Approved (`2026-12-30`)** — A `Store` must have a `StoreManager`; the company owner replaces them atomically (new person or promoted existing `StoreStaff`). Existing `StoreStaff` stay intact under the company. |
| `PD-STM-06` | Whether `Store` suspension affects orders, customer access, or storefront visibility *(beyond `ADR-021` `D-03`)* | **Owner Approved Direction (`2026-12-30`)** — For **temporary** suspension, target behavior is to **lock merchant management access (Merchant Dashboard)** while keeping the customer storefront/orders accessible. *(Note: `ADR-021` `D-03` `Security` suspension rules remain unchanged; aligning storefront/customer middleware for `Temporary` suspension requires a separate code/ADR update.)* |
| `PD-STM-07` | Whether `Additional Owners` can create/request new `Store`s under the `MerchantAccount` | **Retired / N/A (`2026-12-30` — no `Additional Owner` in 4-level model)** |
| `OD-2` | Owner vs. Founding Owner authorization check ordering (`ADR-023` `H-04` — uniform `Forbidden` for `Member`/`Admin`) | **Owner Approved (`2026-12-30`) & Enforced** — Check active `Owner` membership before Founding Owner governance checks. *(Note: `Additional Owner` role remains retired in the 4-level target product model.)* |
| `OD-3` | `StoreManager` delegation & self-target restrictions (`ADR-023`) | **Owner Approved (`2026-12-30`) & Enforced** — Aligned with `PD-STM-02` / `PD-STM-04`: `StoreManager` manages `StoreStaff` only, never self-targets, never mutates another `StoreManager`. |
| `OD-4` | `F-01` vs. `F-01b` scope split (`ADR-023`) | **Pending Owner Decision** |
| `OD-5` | `ICurrentActorAccessor` combined with `actorUserId` parameters (`ADR-023`) | **Pending Owner Decision** |

---

## 7. Related Documents
- [ADR-019](../02-architecture/adr/ADR-019-ADR-018-Model-C-Amendment.md)
- [ADR-020](../02-architecture/adr/ADR-020-Equal-Store-Ownership-Model.md)
- [ADR-021](../02-architecture/adr/ADR-021-Merchant-Ownership-Lifecycle-and-Suspension-Policy.md)
- [ADR-022](../02-architecture/adr/ADR-022-Founding-Owner-and-Merchant-Ownership-Governance.md)
- [ADR-023](../02-architecture/adr/ADR-023-F01-Service-Layer-Actor-Authorization-and-Governance-Boundaries.md)
- [Store-Ownership-Transfer-Policy.md](./Store-Ownership-Transfer-Policy.md)
- [Production-Gaps-and-Decision-Backlog.md](../10-open-items/Production-Gaps-and-Decision-Backlog.md)
