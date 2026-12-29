# Model C Stage 1 & Stage 2 — Architecture Governance & System Provisioning Redesign Proposal

**Status:** `DRAFT — FOR INDEPENDENT ENGINEERING REVIEW — NOT OWNER APPROVED — NO IMPLEMENTATION AUTHORIZED`  
**Date:** `2026-12-29`  
**Target Branch:** `feature/model-c-stage-2-identity-tenant-isolation`  
**Audit Baseline Commit:** `bfb101ab1ddecbdbce1e105cce55bfbe564d1373`  
**Current Scope:** Model C Stage 1 & Stage 2 only (**Stage 3 is STRICTLY PROHIBITED**)  
**Governance States (Unchanged):** `ADR-018 = ACCEPTED (2026-12-27)` · `ADR-019 = ACCEPTED (2026-12-24)` · `ADR-020 = ACCEPTED (2026-12-26)` · `ADR-021 = ACCEPTED (2026-12-26)` · `M0-OP4 = CLOSED` · **`M0 = HOLD`** · **`M1 = BLOCKED`** · **`PRODUCTION_READINESS = BLOCKED`**

> **Verification Level Distinction:** Local verification (`LocalDB`), CI verification (`GitHub Actions` ephemeral SQL Server 2022), PR verification (`pull_request` event gates), and live-environment verification (target SQL Server 2022) are strictly separate. Live-environment verification for Stage 1 & Stage 2 is **`NOT VERIFIED — EVIDENCE REQUIRED`**.

---

## Deliverable 1 — Executive Architecture Summary

### Current Verified Baseline
- **Branch / HEAD:** `feature/model-c-stage-2-identity-tenant-isolation` @ `bfb101ab1ddecbdbce1e105cce55bfbe564d1373` (`0 behind / 8 ahead` of `origin/main` @ `0f64eb97e50a725087cb935859f77cd0b995a970`).
- **Working Tree Note:** Contains 2 locally approved, uncommitted rule files (`.agents/rules/00-operating-contract.md`, `.agents/rules/06-security-testing-and-evidence.md`) explicitly held for the next commit. No source code, tests, migrations, or accepted ADRs were modified in this investigation.
- **Verified CI Runs on `bfb101a`:**
  - `RetailFlow CI` Run `52486064504`: **`completed / success` (`15/15` jobs)**.
  - `RetailFlow Security and Supply Chain` Run `52486064546`: **`completed / success` (`3/3` runnable jobs; `2` PR-only jobs `skipped`: `Dependency Review (PR)`, `RetailFlow Security Gate`)**.
- **Schema / Model Counts on `bfb101a`:** `48` `DbSet<T>`, `36` `Configurations/*.cs`, `55` EF migrations, `55` `ToTable(` snapshot mappings.

### Main Findings & Risks Discovered
1. **New High-Severity Architecture/Security Finding (`ARCH-SEC-001`):** Legacy store-scoped owner-management endpoints in `MerchantEndpoints.Owners.cs` (`MapOwnerEndpoints(group)` registered inside `MerchantEndpoints.cs:34`) sit under `MerchantPortal` whose default Layer 3 filter (`StoreOperationAuthorizationEndpointFilter`, `MerchantAuthorizationHandlers.cs:339`) only enforces **`StoreMembershipRole.StoreStaff`**. Those endpoints do **not** enforce `MerchantAccountMembershipRole.Owner`, allowing an active `StoreStaff` or `StoreManager` member to reach read-only owner/invitation listings and revoke flows without `Owner` membership (and mutating flows are gated only by Fresh TOTP of their own account).
2. **`SystemProvisioningActor` Provisioning Pattern (`SYS-ACT-001`):** Current runtime lazy-insert (`ExecuteSqlInterpolatedAsync` in `SystemProvisioningActor.cs`) is functionally hardened with an 11-point fail-closed check, but remains an **undocumented architectural addition** outside `ADR-019`/`Rev 2.6`, requires runtime duplicate-key race handling inside active transactions, and lacks a deterministic deployment-time verification gate.
3. **`ADR-019` / `ADR-020` / `ADR-021` Governance Transition (`GOV-ADR-001`):** `ADR-020` and `ADR-021` describe `AspNetUsers.StoreId + MerchantOwner` as "current" and multi-store membership as deferred under `ADR-019`, whereas Stage 2 now runs `AppUser -> MerchantAccountMembership -> StoreMembership`. No formal transition ADR currently bridges these accepted decisions.
4. **Live Environment Verification Gap (`LIVE-ENV-001`):** `deploy/sql/apply-runtime-object-permissions.sql` has not been verified under a live least-privilege `retailflow_app` login on target SQL Server 2022.

### Recommended Direction
- **System Actor Provisioning:** **Option B — Dedicated Idempotent, Fail-Closed EF Core Migration** (creating `SystemProvisioningActor` via `retailflow_migrator` with 5-branch validation) paired with retaining runtime read-only `TryVerifyExistingAsync` fail-closed verification (removing runtime `INSERT` fallback).
- **ADR Transition:** **Option C — New `ADR-022` Transition ADR** (preserving `ADR-019`, `ADR-020`, `ADR-021` intact as historical accepted records, plus optional minimal status pointer notes once approved).
- **Immediate Security Fix (Pending Owner Approval / Separate Implementation Task):** Gate `MerchantEndpoints.Owners.cs` strictly with `MerchantAccountMembershipRole.Owner` at Layer 3 before any PR merge or Stage 3 work.

### What Must Not Change
- Equal ownership semantics (no Primary/Secondary Owner hierarchy).
- Last active owner protection and canonical 7-level `AppLock` hierarchy (`L1 -> L2 -> L2b -> L3 -> L4 -> L5 -> L6`).
- `ADR-021 D-03` (`Temporary`/`Security`/`LegacyUnknown` suspension), `D-04` (Fresh TOTP), and `D-05` (`410 Gone` legacy direct owner creation).
- All Stage 2 SQL triggers (`52100`, `52101`, `52102`, `52103`, `52110`), `Down()` guard (`52112`), and `H22` `StoreIdForForeignKey`.
- `M0 = HOLD`, `M1 = BLOCKED`, `PRODUCTION_READINESS = BLOCKED`.

---

## Deliverable 2 — `SystemProvisioningActor` Architecture Review

### Current Design & Complete Dependency Graph
- **Definition:** `src/RetailFlow.Infrastructure/Identity/SystemProvisioningActor.cs` (`lines 1–164`).
  - Deterministic ID: `11111111-1111-1111-1111-111111111199`
  - `UserName`: `system-provisioning-actor` / `Email`: `system-provisioning@internal.invalid`
  - `IsActive = false`, `PasswordHash = null`, `StoreId = null`, `LockoutEnabled = true`, `LockoutEnd = DateTimeOffset.MaxValue`, `TwoFactorEnabled = false`, `MfaEnrollmentStatus = NotEnrolled`, `EmailConfirmed = false`, `PhoneNumberConfirmed = false`, zero `UserRoles`, zero `MerchantAccountMemberships`.
  - Uses parameterized `ExecuteSqlInterpolatedAsync` (`lines 76–95`) so unrelated tracked entities in the caller's `DbContext` are never flushed prematurely.
  - Catches `SqlException` `2601`/`2627` (`line 97`) and re-runs `TryVerifyExistingAsync`.
- **Call Sites (Verified via `git grep`):**
  1. `src/RetailFlow.Infrastructure/Identity/AuthService.Registration.cs:211` (`CreateMerchantOwnerAsync`)
  2. `src/RetailFlow.Infrastructure/Identity/AuthService.AdminAndInvitations.cs:708` (`AcceptMerchantInvitationAsync`)
  3. `tests/RetailFlow.Api.IntegrationTests/TestMembershipSeedHelper.cs:85`
  4. `tests/RetailFlow.E2E.Seeder/Program.cs:383`
- **Audit FK Constraint:** `MembershipAuditLogConfiguration.cs:40, 98–99` defines `ActorUserId` as `NOT NULL` with `FK_MembershipAuditLogs_AspNetUsers_ActorUserId` (`Restrict`). This is a database-level FK constraint requiring a persisted `AspNetUsers` row.

### Security Invariants & Subtle Edge Cases
- **Verified Invariants:** All 11 properties checked in `TryVerifyExistingAsync` (`lines 112–162`).
- **Transaction / Exception Nuance:** Catching `2601`/`2627` inside an active caller transaction works for simple single-statement duplicate-key errors under default `XACT_ABORT OFF`, **but** if `SET XACT_ABORT ON` is active on a connection/session, a unique violation can abort the transaction (`XACT_STATE() = -1`), making the subsequent `TryVerifyExistingAsync` fail or corrupt the caller's rollback path. Moving creation out of runtime eliminates this race entirely.
- **Audit Attribution Risk:** `ResolveAuditActorAsync` falls back to `SystemProvisioningActor` whenever `candidateActorUserId` is null/empty/missing in `AspNetUsers`. This is safe for genuine automated provisioning, but **must not** silently mask bugs where a human-initiated flow forgets to pass `actor.UserId`. Calling code should pass `SystemProvisioning:NoPersistedActor` only for documented system/legacy paths.

### Architecture Alternatives Comparison

| Option | Runtime `INSERT` Needed? | Works with SQL Scripts? | Eliminates Runtime Race? | Risk / Trade-off | Recommendation |
|---|---|---|---|---|---|
| **A. Lazy Runtime Provisioning (Current)** | Yes | N/A | No (`2601`/`2627` inside tx) | Simple, zero migration, but couples runtime to system-actor creation and `XACT_ABORT` behavior. | Interim only |
| **B. Dedicated EF Core Migration (5-Branch Fail-Closed)** | **No** | **Yes** | **Yes** | Cleanest separation of duties (`retailflow_migrator` creates, runtime only reads/verifies). Requires 1 additive migration + down-guard. | **RECOMMENDED** |
| **C. EF Core `UseSeeding` / `UseAsyncSeeding`** | No (runs on Migrate) | **No** (per Microsoft Learn, skipped on external SQL scripts) | Partial (sync delegate required for tooling) | Unreliable if DBA/pipeline executes generated SQL scripts directly. | Not recommended |
| **D. Dedicated Deployment Initializer Job** | No | Separate step | Yes | Extra moving part to orchestrate and monitor between migrate and app start. | Over-engineered for 1 deterministic row |
| **E. Nullable `ActorUserId` + `ActorType` Schema Change** | No | Yes | Yes | Breaks existing `NOT NULL` FK contract; requires broad schema/query/audit refactoring without solving a proven Stage 1/2 blocker. | Defer unless multi-actor auditing expands in future |

### Deployment & Database Permission Analysis (`deploy/sql/`)
- **`deploy/sql/init-least-privilege.sql:45–46`:** Grants `SELECT, INSERT, UPDATE, DELETE ON SCHEMA::[dbo]` to `retailflow_runtime_role` (`retailflow_app`) and `DENY ALTER ON SCHEMA::[dbo]`. Thus `retailflow_app` **currently has `INSERT` on `dbo.AspNetUsers`** (also needed for normal user registration).
- **`deploy/sql/init-least-privilege.sql:58–66`:** `retailflow_migrator` holds `db_ddladmin`, `db_datareader`, `db_datawriter` (never used by runtime).
- **`deploy/sql/apply-runtime-object-permissions.sql:37–76`:** Applies object-level `DENY` on `PlatformAuditLogs` (`UPDATE, DELETE`), `MerchantAccountMemberships` (`DELETE`), `StoreMemberships` (`DELETE`), `MembershipAuditLogs` (`UPDATE, DELETE`), and `LegacyOwnerInvitationProvenance` (`INSERT, UPDATE, DELETE`).
- **Migration-Provisioning Benefit:** Moving `SystemProvisioningActor` insertion to `retailflow_migrator` aligns with separation of duties (runtime never needs to create system identity rows) and preserves 100% compatibility with all existing `DENY` rules.

### Recommended Migration & Rollback Design (Design Only — Do NOT Implement Yet)
1. **5-Branch Fail-Closed SQL in `Up()`:**
   - Branch 1 (`ID` absent, `NormalizedUserName` absent, `NormalizedEmail` absent): `INSERT` exact deterministic row.
   - Branch 2 (`ID` exists, all 11 invariants valid, zero roles, zero memberships): no-op (preserve).
   - Branch 3 (`ID` exists, any invariant invalid/tampered): `THROW 52120, 'SystemProvisioningActor tampered or invalid.', 1`.
   - Branch 4 (`ID` absent, `NormalizedUserName` collides with another row): `THROW 52121, 'SystemProvisioningActor username collision.', 1`.
   - Branch 5 (`ID` absent, `NormalizedEmail` collides with another row): `THROW 52122, 'SystemProvisioningActor email collision.', 1`.
2. **Rollback (`Down()`):** Fail closed (`THROW 52123`) if any `MembershipAuditLogs.ActorUserId = 11111111-1111-1111-1111-111111111199` exists; otherwise delete the deterministic row.
3. **Runtime Simplification:** `SystemProvisioningActor.ResolveAuditActorAsync` verifies via `TryVerifyExistingAsync` only (no runtime `INSERT`), throwing fail-closed if missing or tampered.

---

## Deliverable 3 — ADR Transition Review (`ADR-019` / `ADR-020` / `ADR-021`)

### Clause-by-Clause Analysis

| ADR & Clause | Recorded Statement | Stage 2 Reality | Classification |
|---|---|---|---|
| `ADR-019` §4 Decision 11 (`#L42`) | Target identity is `AppUser → MerchantAccountMembership → StoreMembership` + `StoreCustomerProfile`. | Implemented in Stage 2 (`20261228174755_AddStage2IdentityAndTenantIsolation`). | **Aligned** |
| `ADR-019` §11 (`#L97`) | Footer still says `ADR-018 = PROPOSED`, `M0-OP4 = PENDING`. | Superseded by 2026-12-27 `ADR-018` acceptance & `M0-OP4 = CLOSED`. | **Historical Snapshot (Stale Footer)** |
| `ADR-020` §Options/Decision (`#L25, #L32, #L47`) | Lists `AspNetUsers.StoreId + MerchantOwner` as "current" and multi-store membership / staff roles as "deferred / future". | Stage 2 implements multi-store memberships and `StoreManager`/`StoreStaff` roles. Equal ownership (no Primary Owner) **is preserved**. | **Historical Implementation Description — Needs Transition ADR** |
| `ADR-021` §1/§2 (`#L12, #L17, #L20, #L38`) | Equal ownership via `/api/stores/{slug}/merchant/owners`, last active owner lock `StoreLifecycle:{storeId:N}`. | Stage 2 adds `MerchantAccountOwnerSet` (`L2`) lock in `MerchantMembershipService` + `A-001`–`A-008` account endpoints. **Finding `ARCH-SEC-001`:** legacy `MerchantEndpoints.Owners.cs` lacks `Owner` role check! | **Operational Gap (`ARCH-SEC-001`) + Transition ADR Needed** |

### Membership Role & Equal Ownership Verification
- `MerchantAccountMembershipRole`: `Owner = 1`, `Admin = 2`, `Member = 3` (lower value = higher privilege).
- `StoreMembershipRole`: `StoreManager = 1`, `StoreStaff = 2` (operational store-scoped roles — **NOT** ownership ranks above or below `Owner`).
- **Equal Ownership:** Zero `PrimaryOwnerUserId` column, zero `StoreOwnerships` table, zero creation-order privilege. All active `Owner` memberships in a `MerchantAccount` have equal authority.
- **Confirmed Defect (`ARCH-SEC-001`):** `MerchantEndpoints.Owners.cs` (`MapOwnerEndpoints(group)` in `MerchantEndpoints.cs:34`) inherits `StoreOperationAuthorizationEndpointFilter` (`StoreStaff` minimum) rather than requiring `MerchantAccountMembershipRole.Owner`. This must be remediated in a dedicated approved implementation task.

### Canonical Last-Active-Owner Invariant
```text
For every Active MerchantAccount (ma.Status = Active):
  COUNT(mam WHERE mam.MerchantAccountId = ma.Id
              AND mam.Role = Owner
              AND mam.Status = Active) >= 1
```
Enforced under transaction-scoped `sp_getapplock`:
- `L2` (`RetailFlow:MerchantAccountOwnerSet:{merchantAccountId:N}`, `Exclusive`) acquired strictly **before** `L3` (`RetailFlow:MerchantAccountMembership:{membershipId:N}`, `Exclusive`).
- Single rollback-and-retry in `MerchantMembershipService` closes the TOCTOU window where an `Admin` is promoted to `Owner` between metadata read and `L3` acquisition.

### Transition ADR Alternatives Comparison
- **Option A (`ADR-022` Transition Addendum only):** Strong historical preservation, leaves stale "current" wording in `ADR-020`/`ADR-021`.
- **Option B (Amend `ADR-020`/`ADR-021` in place):** Risks rewriting accepted history.
- **Option C (`ADR-022` + minimal clarifying cross-reference notes in `ADR-020`/`ADR-021`):** **RECOMMENDED** — preserves decision history per `.agents/rules/02-architecture-and-adr.md` while preventing readers from misinterpreting superseded "current" statements.
- **Option D (Implementation docs only):** Rejected — insufficient authority for accepted ADR governance.

---

## Deliverable 4 — Risk Register

| Risk ID | Severity | Affected Component | Evidence | Root Cause | Prob. | Impact | Mitigation | Owner Decision? | Verification |
|---|---|---|---|---|---|---|---|---|---|
| **ARCH-SEC-001** | **High** | `MerchantEndpoints.Owners.cs` / `MerchantEndpoints.cs:34` | `StoreOperationAuthorizationEndpointFilter` only checks `StoreStaff` | Legacy store-scoped owner endpoints moved onto `MerchantPortal` without `MerchantAccountMembershipRole.Owner` check | High | High | Require `MerchantAccountMembershipRole.Owner` on `MapOwnerEndpoints` (or retire in favor of `A-001`–`A-008`) | Yes (confirm keep+harden vs. deprecate) | HTTP 403 tests for `StoreStaff`/`StoreManager`/`Admin` |
| **SYS-ACT-001** | **Medium** | `SystemProvisioningActor.cs` | `ExecuteSqlInterpolatedAsync` + `2601`/`2627` catch | Lazy runtime creation not in `ADR-019`/`Rev 2.6`; sensitive to `XACT_ABORT ON` | Low | Medium | Option B: 5-branch fail-closed EF migration + read-only runtime check | Yes (approve migration) | 5-branch migration + rollback + runtime tests |
| **GOV-ADR-001** | **Medium** | `ADR-019` / `ADR-020` / `ADR-021` | Stale "current" single-store wording | Stage 2 transitioned to Model C memberships without transition ADR | Medium | Medium | Approve `ADR-022` (Option C) | Yes | Governance review |
| **LIVE-ENV-001** | **Medium** | `deploy/sql/apply-runtime-object-permissions.sql` | Static inspection only | Not executed against live `retailflow_app` on target SQL Server 2022 | Medium | High | Execute & verify on target/staging SQL Server 2022 | No (ops gate) | Live `DENY` proof under `retailflow_app` |
| **CI-PR-001** | **Low** | `RetailFlow Security #52486064546` | 2 PR-only jobs `skipped` | `push` event does not trigger PR-only checks | Low | Low | Run on Stage 2 PR | No | PR Security Gate green |

---

## Deliverable 5 — Official References

1. **EF Core 10 Data Seeding (`UseSeeding` / `UseAsyncSeeding`):** [https://learn.microsoft.com/en-us/ef/core/modeling/data-seeding](https://learn.microsoft.com/en-us/ef/core/modeling/data-seeding) — Documents that `UseSeeding`/`UseAsyncSeeding` do **not** run when external SQL scripts are executed, directly justifying Option B (migration) over Option C for RetailFlow.
2. **EF Core 10 Transactions & Savepoints:** [https://learn.microsoft.com/en-us/ef/core/saving/transactions](https://learn.microsoft.com/en-us/ef/core/saving/transactions) — Governs transaction participation and rollback safety.
3. **SQL Server `sp_getapplock`:** [https://learn.microsoft.com/en-us/sql/relational-databases/system-stored-procedures/sp-getapplock-transact-sql?view=sql-server-ver17](https://learn.microsoft.com/en-us/sql/relational-databases/system-stored-procedures/sp-getapplock-transact-sql?view=sql-server-ver17) — Defines `@LockOwner = 'Transaction'`, return codes `0`, `1`, `-1`, `-2`, `-3`, `-999`.
4. **ASP.NET Core 10 Resource-Based Authorization:** [https://learn.microsoft.com/en-us/aspnet/core/security/authorization/resourcebased?view=aspnetcore-10.0](https://learn.microsoft.com/en-us/aspnet/core/security/authorization/resourcebased?view=aspnetcore-10.0) — Confirms handler/requirement pattern for `MerchantAccountOperationRequirement`.
5. **OWASP Authorization & Multi-Tenant Security Cheat Sheets:** [https://cheatsheetseries.owasp.org/cheatsheets/Authorization_Cheat_Sheet.html](https://cheatsheetseries.owasp.org/cheatsheets/Authorization_Cheat_Sheet.html) & [https://cheatsheetseries.owasp.org/cheatsheets/Multi_Tenant_Security_Cheat_Sheet.html](https://cheatsheetseries.owasp.org/cheatsheets/Multi_Tenant_Security_Cheat_Sheet.html) — Least privilege, fail-closed deny-by-default enforcement on every endpoint.

---

## Deliverable 6 — Implementation Readiness Assessment

| Proposed Action | Classification |
|---|---|
| Fix `ARCH-SEC-001` (`MerchantEndpoints.Owners.cs` `Owner` Layer 3 check) | **Ready for implementation after owner approval** (TDD Red→Green) |
| Option B: 5-branch `SystemProvisioningActor` migration + remove runtime `INSERT` | **Requires owner decision** (then TDD Red→Green) |
| Approve `ADR-022` Transition ADR (Option C) | **Requires owner decision** |
| Execute `apply-runtime-object-permissions.sql` on live SQL Server 2022 | **Requires database/deployment validation** |
| `UseSeeding`/`UseAsyncSeeding` (Option C) | **Not recommended** |

---

## Deliverable 7 — Proposed `ADR-022` Draft

> **DRAFT — NOT ACCEPTED — FOR PROJECT OWNER APPROVAL**
>
> **Title:** ADR-022: Transition from Single-Store Ownership (`ADR-020`/`ADR-021`) to Model C Membership Authority (`ADR-019`) & Deterministic `SystemProvisioningActor`  
> **Status:** `Proposed`  
> **Date:** `2026-12-29`  
> **Extends / Clarifies:** `ADR-019`, `ADR-020`, `ADR-021` (does **not** rewrite historical records)
>
> 1. **Context:** `ADR-020` and `ADR-021` recorded equal single-store ownership (`AspNetUsers.StoreId + MerchantOwner`). Stage 2 implements `ADR-019` Model C (`AppUser -> MerchantAccountMembership -> StoreMembership`).
> 2. **Decision Drivers:** Preserve equal ownership (no Primary Owner), last-active-owner safety, strict `StoreManager`/`StoreStaff` operational separation, and deterministic least-privilege audit attribution.
> 3. **Decision:**
>    - `MerchantAccountMembership -> StoreMembership` is the authoritative runtime access model for Stage 2+.
>    - `MerchantAccountMembershipRole.Owner` accounts remain strictly equal (no hierarchy or creation-order privilege).
>    - `StoreManager` and `StoreStaff` are **operational store-scoped roles**, never ownership ranks. All owner-management endpoints (including legacy `/api/stores/{slug}/merchant/owners*`) **must** require active `MerchantAccountMembershipRole.Owner`.
>    - Last active owner protection is enforced at the `MerchantAccount` level under `L2` (`MerchantAccountOwnerSet`) before `L3` (`MerchantAccountMembership`).
>    - `SystemProvisioningActor` (`11111111-1111-1111-1111-111111111199`) is a deterministic, non-loginable, platform-scoped technical audit actor provisioned via a 5-branch fail-closed EF Core migration (removing runtime `INSERT`).
> 4. **Supersession Scope:** Supersedes *only* the "current representation" wording in `ADR-020`/`ADR-021` regarding `AspNetUsers.StoreId + MerchantOwner` as sole authority. All core invariants (equal ownership, last-owner protection, suspension kinds, fresh TOTP, `410 Gone`) remain binding.

---

## Deliverable 8 — System Actor Redesign Proposal (Target Design)

- **Identity:** Fixed `Guid` `11111111-1111-1111-1111-111111111199`, `UserName = "system-provisioning-actor"`, `Email = "system-provisioning@internal.invalid"`, `StoreId = NULL`, `IsActive = 0`, `PasswordHash = NULL`, `LockoutEnabled = 1`, `LockoutEnd = 9999-12-31`, `TwoFactorEnabled = 0`, `MfaEnrollmentStatus = NotEnrolled`, `EmailConfirmed = 0`, `PhoneNumberConfirmed = 0`, zero roles, zero memberships.
- **Provisioning:** Dedicated additive EF Core migration (`retailflow_migrator`) implementing the 5-branch fail-closed T-SQL contract (`THROW 52120/52121/52122` on tamper/conflict; `THROW 52123` on `Down()` if referenced by `MembershipAuditLogs`).
- **Runtime:** `SystemProvisioningActor.ResolveAuditActorAsync` performs read-only `TryVerifyExistingAsync` (zero `INSERT` at runtime; fails closed if missing or tampered).
- **Permissions:** Compatible with `deploy/sql/init-least-privilege.sql` and `deploy/sql/apply-runtime-object-permissions.sql` without granting any new runtime privilege.

---

## Deliverable 9 — Verification Matrix (Required Tests Before Implementation Closure)

| Test Name | Scenario | Expected Result | Invariant | Level |
|---|---|---|---|---|
| `OwnerEndpoints_DenyStoreStaffAndStoreManager` | `StoreStaff` / `StoreManager` calls `/api/stores/{slug}/merchant/owners` & `/owner-invitations*` | `403 Forbidden` | `ARCH-SEC-001` | HTTP Integration |
| `OwnerEndpoints_AllowEqualOwners` | Two active `Owner`s perform owner-management operations | Equal `200`/`201` (with Fresh TOTP) | `ADR-020` | HTTP Integration |
| `Migration_SystemActor_5Branches` | Fresh DB, valid existing, tampered active, ID conflict, username/email conflict | Insert / no-op / `THROW 52120..52122` | `SYS-ACT-001` | SQL Integration |
| `Migration_SystemActor_DownGuard` | Rollback with vs. without audit references | `THROW 52123` / clean delete | Audit integrity | SQL Integration |
| `SystemActor_RuntimeNoInsert_FailClosed` | Runtime calls `ResolveAuditActorAsync` when row missing/tampered | Throws `InvalidOperationException` | Separation of duties | SQL Integration |
| `Concurrent_OwnerDemotion_And_AdminPromotion` | Parallel `L2`/`L3` race | `>= 1` active `Owner`, zero deadlocks | `ADR-021 D-02` | SQL Integration |

---

## Deliverable 10 — Decision Register & Final Recommendation

| Decision ID | Question | Recommended Decision | Evidence | Owner Approval Required |
|---|---|---|---|---|
| **DEC-01** | Legacy `MerchantEndpoints.Owners.cs` authorization (`ARCH-SEC-001`) | Require `MerchantAccountMembershipRole.Owner` at Layer 3 (or deprecate in favor of `A-001`–`A-008`). | `MerchantEndpoints.cs:34`, `MerchantAuthorizationHandlers.cs:339` | **Yes** |
| **DEC-02** | `SystemProvisioningActor` provisioning mechanism | **Option B** — 5-branch fail-closed EF Core migration + read-only runtime check. | `SystemProvisioningActor.cs`, EF Core 10 `UseSeeding` docs | **Yes** |
| **DEC-03** | `ADR-019` / `ADR-020` / `ADR-021` transition governance | **Option C** — Adopt `ADR-022` + minimal clarifying cross-reference pointers. | `ADR-019`, `ADR-020`, `ADR-021` | **Yes** |
| **DEC-04** | Stage 3 start | **Keep prohibited** until `DEC-01`–`DEC-03` implemented/verified and live SQL 2022 prerequisites scheduled. | `M0 = HOLD`, `M1 = BLOCKED` | **Yes** |

### Final Summary
- **Does current Stage 1/2 implementation need code changes?** **Yes** — specifically to close **`ARCH-SEC-001`** (`MerchantEndpoints.Owners.cs` Layer 3 `Owner` check) and (if Option B is approved) migrate `SystemProvisioningActor` to a deterministic 5-branch EF Core migration.
- **Stage 3 remains STRICTLY PROHIBITED.**

## FINAL GATE

**`READY FOR OWNER REVIEW — DESIGN ONLY`**
