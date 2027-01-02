# ADR-023: F-01 Service-Layer Actor Authorization Boundary & Governance Boundaries

**Status:** Partially Accepted (`OD-1`, `OD-2`, `OD-3`, `OD-4` **Accepted** by Project Owner on `2026-12-30`; `OD-5` remains **Proposed — Pending Owner Decision**)
**Date:** 2026-12-30
**Owner / Approver:** Project Owner
**Related Work Package:** `F-01` / `F-01-R1` (`S2-AUTHZ-F01`), `F-01b` (deferred)

## Context

During the independent audit of Model C Stage 1 & Stage 2 (`feature/model-c-stage-2-identity-tenant-isolation`, later merged to `main` via PR #161 at `9b8bc8c8d082421fbd594146c528faa57264e7cf`), finding **F-01** established that sensitive membership and account-lifecycle services relied partly on upstream HTTP endpoint filters for actor authorization rather than enforcing a bypass-resistant actor boundary inside the application/service layer itself.

A subsequent independent security and concurrency review of commit `c520a966e9e3ce26f0ab9205e0a1bf0829e659c4` issued `APPROVE WITH REQUIRED FIXES` with four High-risk findings (`H-01` through `H-04`), five Medium/Low findings (`M-01` through `M-05`), and five architectural decisions (`OD-1` through `OD-5`) requiring explicit ADR traceability. An additional locked-provisioning side-effect defect was confirmed in `StoreMembershipService.AssignForSystemProvisioningWithinLockedTransactionAsync` during the `F-01-R1` closeout review.

Related governance records:
- [ADR-020](./ADR-020-Equal-Store-Ownership-Model.md) (`Accepted`)
- [ADR-021](./ADR-021-Merchant-Ownership-Lifecycle-and-Suspension-Policy.md) (`Accepted`)
- [ADR-022](./ADR-022-Founding-Owner-and-Merchant-Ownership-Governance.md) (`Accepted`)
- [Production-Gaps-and-Decision-Backlog.md](../../10-open-items/Production-Gaps-and-Decision-Backlog.md)
- [Feature-Code-Test-Matrix.md](../../09-traceability/Feature-Code-Test-Matrix.md)

## Decision Drivers

- **Fail-closed service boundary:** Direct invocation of `MerchantMembershipService`, `StoreMembershipService`, and PlatformAdmin-only `AuthService` lifecycle methods must never bypass actor authorization.
- **No untrusted actor spoofing:** Interactive actor identity must come from the validated ASP.NET Core `HttpContext.User` principal via a scoped `ICurrentActorAccessor`, revalidated against freshly queried SQL Server state under lock.
- **Canonical concurrency control:** Preserve the 7-level SQL Server application lock hierarchy (`L1 -> L2 -> L2b -> L3 -> L4 -> L5 -> L6`) with deterministic GUID ordering for peer locks (`L3`, `L5`) and runtime `APPLOCK_MODE('public', resource, 'Transaction')` validation for caller-owned locked scopes.
- **No information oracle:** Non-Owner callers must receive a uniform `Forbidden` result rather than error codes disclosing whether a Founding Owner designation exists.
- **Zero persistence side effects on rejection:** System provisioning must validate caller-owned transactions and required application locks **before** resolving or inserting `SystemProvisioningActor`.
- **Least change & explicit scope:** Keep `F-01b` (`PlatformStoreService`, `AuthService.DeactivateUserAsync`) separate from `F-01` / `F-01-R1`.

## Options Considered

1. **Option A — Endpoint-only authorization filters:** Keep authorization exclusively in ASP.NET Core endpoints. *Rejected:* any internal service caller, background job, or future endpoint can bypass invariants.
2. **Option B — Fully replace all service signatures removing `actorUserId`:** Breaks existing API/test contracts unnecessarily in a single step. *Deferred* beyond `F-01-R1`.
3. **Option C — Hybrid Boundary (`ICurrentActorAccessor` + internal provisioning contracts + locked-transaction validation):** Implemented in `F-01` / `F-01-R1`. Enforces authenticated actor checks inside public interactive service methods, separates non-interactive provisioning behind `internal` interfaces (`IMerchantMembershipSystemProvisioning`, `IStoreMembershipSystemProvisioning`), validates transaction ID and SQL Server `APPLOCK_MODE` before any side effect, and preserves existing public `actorUserId` signatures with strict mismatch rejection.

## Decisions (`OD-1` through `OD-5`)

| ID | Topic | Proposed Decision | Status |
|---|---|---|---|
| `OD-1` | PlatformAdmin separation from Merchant Membership Services | Reject `ActorKind.PlatformAdmin` in merchant-only `MerchantMembershipService` and `StoreMembershipService`; PlatformAdmin operations use separate controlled workflows (`AuthService` / future central governance endpoints). | **Accepted — Project Owner Approved (`2026-12-30`)** |
| `OD-2` | Owner vs. Founding Owner authorization boundaries | Evaluate active `MerchantAccount` `Owner` membership **before** Founding Owner governance checks (`H-04`) so `Member`/`Admin` callers receive uniform `Forbidden` instead of `founding_owner_required` or `founding_owner_designation_missing`. | **Accepted — Project Owner Approved (`2026-12-30`)** |
| `OD-3` | StoreManager delegation & self-target restrictions | Non-Founding-Owner `StoreManager` actors may only manage `StoreStaff` targets on the assigned store (checking **both** `existingTargetRole` and requested `targetRole`, `H-01`), must hold an `L5 Shared` lock on their own active `StoreManager` membership (`H-03`), and are barred from self-targeting. | **Accepted — Project Owner Approved (`2026-12-30`)** |
| `OD-4` | `F-01b` scope separation | Separate `F-01b` (`PlatformStoreService`, `IMerchantStoreOwnerInvitationService`, `AuthService.DeactivateUserAsync`) into its own work package, implemented on `2026-12-30` with local SQL Server LocalDB verification (`12/12` passed). | **Accepted — Project Owner Approved & Implemented Locally (`2026-12-30`)** |
| `OD-5` | `ICurrentActorAccessor` combined with existing `actorUserId` parameters | Retain existing `actorUserId` parameters temporarily for contract stability, while enforcing `ICurrentActorAccessor` as the sole trusted identity source (`ResolveInteractiveActor` / `ResolvePlatformAdminActor`). **Required guardrails:** (1) `ICurrentActorAccessor` is the sole trusted identity source; (2) missing trusted identity fails closed; (3) any non-empty mismatch between `actorUserId` and session identity is rejected as `Forbidden`; (4) `actorUserId` must never be used for authorization decisions or Audit Log actor attribution; (5) any `Guid.Empty` caller usage remains strictly transitional and tracked for explicit rejection under `M-04`; (6) parameter removal is deferred to a dedicated refactor once callers and tests are inventoried. | **Proposed — Conditional Retention Recommended (Awaiting Explicit Owner Sign-Off)** |

## Security, Concurrency & Domain Implications

### Security
- Eliminates horizontal/vertical privilege escalation between peer `StoreManager` memberships (`H-01`).
- Eliminates Founding Owner designation/existence oracle for non-Owner callers (`H-04`).
- Ensures `SystemProvisioningActor` remains inactive, passwordless, permanently locked out, MFA-free, roleless, membershipless, and platform-scoped, and is never created when locked-provisioning validation fails.

### Concurrency
- `AuthService.AcceptMerchantInvitationAsync` acquires strictly `L2 Excl -> L2b Excl -> L4 Excl` and delegates to internal locked provisioning contracts with zero `L3` acquisition under `L4` (`H-02`).
- Acting `StoreManager` memberships are locked with `L5 Shared` (after `L4` in `AssignCoreAsync`, or in deterministic GUID order alongside target `L5 Excl` in `ChangeRoleCoreAsync`/`TransitionStatusAsync`) (`H-03`).
- Peer `L3` and `L5` lock pairs are always acquired in ascending `Guid.CompareTo` order.
- **Limitation:** SQL Server `sys.sp_getapplock` tests prove application-lock ordering and contention on the tested paths only; they do **not** prove database-wide freedom from row/key/page-level deadlocks across unrelated tables.

### Domain
- Preserves existing `ADR-022` model (`MerchantAccount.FoundingOwnerMembershipId`, equal operational `Owner` memberships, no `PrimaryOwner`/`SecondaryOwner` roles).
- No database schema changes or EF Core migrations are introduced by `F-01-R1`.

## Consequences & Risks

- **Positive:** Defense-in-depth authorization at the service boundary; deterministic lock verification; zero side effects on rejected locked provisioning.
- **Negative / Residual Risks:**
  - `M-01`: `AuthService.cs` falls back to `new MerchantMembershipService(...)` / `new StoreMembershipService(...)` if DI does not implement the internal provisioning interfaces.
  - `M-02`: `RetailFlow.Infrastructure.csproj` grants `InternalsVisibleTo` to `RetailFlow.E2E.Seeder`.
  - `M-03`: `HttpCurrentActorAccessor` classifies `ActorKind.PlatformAdmin` from role claim without checking `!homeStoreId.HasValue` (DB `IsActivePlatformAdminAsync` enforces `u.StoreId == null`).
  - `M-04`: `ResolveInteractiveActor` accepts `Guid.Empty` as `claimedActorUserId` while still returning the authenticated `current.UserId`.
  - `M-05`: Several early `Forbidden` returns in `AuthService.AdminAndInvitations.cs` rely on `await using var tx` disposal rollback rather than explicit `RollbackAsync`.
  - `F-01b` (`PlatformStoreService`, `AuthService.DeactivateUserAsync`) remains out of scope for `F-01-R1` and was implemented separately on `main` @ `fdc7d91` (uncommitted).

## F01B-09 Final Security Hardening & Closure Verification Addendum (`2026-12-30`)

- **Status:** **Final Hardening Complete & Single-Run Verified Locally** on branch `feature/f01b09-invitation-security-remediation` (based on `fdc7d91`, uncommitted). Release build: `0` errors, `0` production warnings (`1` expected `CS0618` test warning on `MerchantInvitation.Create` in `FoundingOwnerAuthorizationEnforcementTests.cs:622`). `RetailFlow.Domain.UnitTests`: **`142/142` Passed** (`53 ms`). Single clean 9-suite SQL Server LocalDB run (`nine-suite-final-run.trx` on `(localdb)\MSSQLLocalDB`, `RetailFlowTest_*` only; `RetailFlowProduct` untouched): **`54/54` Passed, `0` Failed, `0` Skipped** (`3 m 42 s`).
- **`IA-13` Decision — `IdentityRoleNames.MerchantOwner` Semantics (Option A):** Kept strictly as a broad Merchant Dashboard login/MFA policy role (`RequireMerchantMfa = true`, `MerchantPortal`). **Zero** Founding Owner governance operations rely on `IdentityRoleNames.MerchantOwner` alone; all governance endpoints/services independently validate persisted `MerchantAccount.Status == Active`, `MerchantAccountMembership.Status == Active`, `Role == Owner`, `FoundingOwnerMembershipId == ActorMembershipId`, and `AspNetUsers.IsActive == true`.
- **Remediated (`IA-10`–`IA-12` + Prior `IA-01`–`IA-09`):**
  - `IA-10` (`MerchantEndpoints.Team.cs`): Re-reads and revalidates `Store.MerchantAccountId == store.MerchantAccountId && Store.Status == StoreStatus.Active` **under `L4 StoreLifecycle` lock** before adding `StoreStaff` (`409 store_not_active`).
  - `IA-11` (`MerchantEndpoints.Team.cs`): Replaced global `.Take(2)` email lookup with scope-first resolution (target `StoreId` -> target `MerchantAccount` members -> unambiguous global fallback) to avoid false ambiguity from unrelated stores under `RequireUniqueEmail = false`.
  - `IA-12` (`MerchantAccountInvitationService.cs`, `AuthService.AdminAndInvitations.cs`): Revalidates `AspNetUsers.IsActive == true` for the Founding Owner issuer/actor under lock in `CreateAsync`, `ResendAsync`, `RevokeAsync`, `AcceptForExistingUserAsync`, and `AuthService.AcceptMerchantInvitationAsync`.
  - `MerchantInvitationPolicy` (`src/RetailFlow.Domain/Identity/MerchantInvitationPolicy.cs`): Single authoritative policy permitting **only** `(Account, Owner, null)` and `(Store, Member, StoreManager)`.
  - Renamed `MerchantInvitation_FullLifecycle_OutboxFragment_Replay_CrossTenant_And_Concurrency` → `LegacyMerchantOwnerInvitationEndpoints_Return410Gone`.
- **Remaining Gates:** GitHub Actions CI via PR (pending push/PR authorization). `OD-5` remains **Proposed — Pending Owner Decision**. Model C Stage 3 remains **PROHIBITED**.

## Evidence & Verification

- `CODE:`
  - `src/RetailFlow.Infrastructure/Identity/MerchantGovernanceAuthorization.cs`
  - `src/RetailFlow.Infrastructure/Identity/MerchantMembershipService.cs`
  - `src/RetailFlow.Infrastructure/Identity/StoreMembershipService.cs`
  - `src/RetailFlow.Infrastructure/Identity/AuthService.AdminAndInvitations.cs`
  - `src/RetailFlow.Infrastructure/Identity/HttpCurrentActorAccessor.cs`
  - `src/RetailFlow.Infrastructure/Identity/SystemProvisioningActor.cs`
  - `src/RetailFlow.Infrastructure/Identity/AppLockResourceFactory.cs`
- `TEST:`
  - `tests/RetailFlow.Api.IntegrationTests/F01ServiceLayerActorAuthzTests.cs`
  - `tests/RetailFlow.Api.IntegrationTests/F01R1CloseoutConcurrencyTests.cs`
  - `tests/RetailFlow.Api.IntegrationTests/Stage2AuthzRemediationPhase1Tests.cs`
  - `tests/RetailFlow.Api.IntegrationTests/FoundingOwnerAuthorizationEnforcementTests.cs`
- `STANDARD:`
  - SQL Server `sys.sp_getapplock`: https://learn.microsoft.com/en-us/sql/relational-databases/system-stored-procedures/sp-getapplock-transact-sql?view=sql-server-ver17
  - SQL Server `APPLOCK_MODE`: https://learn.microsoft.com/en-us/sql/t-sql/functions/applock-mode-transact-sql?view=sql-server-ver17
  - SQL Server `sys.dm_tran_locks`: https://learn.microsoft.com/en-us/sql/relational-databases/system-dynamic-management-views/sys-dm-tran-locks-transact-sql?view=sql-server-ver17
  - SQL Server Blocking Guidance: https://learn.microsoft.com/en-us/troubleshoot/sql/database-engine/performance/understand-resolve-blocking
  - EF Core 10 Transactions: https://learn.microsoft.com/en-us/ef/core/saving/transactions
  - ASP.NET Core 10 Resource-Based Authorization: https://learn.microsoft.com/en-us/aspnet/core/security/authorization/resource-based
  - ASP.NET Core 10 Policy-Based Authorization: https://learn.microsoft.com/en-us/aspnet/core/security/authorization/policies
  - .NET Dependency Injection Service Lifetimes: https://learn.microsoft.com/en-us/dotnet/core/extensions/dependency-injection/service-lifetimes
  - OWASP Authorization Cheat Sheet: https://cheatsheetseries.owasp.org/cheatsheets/Authorization_Cheat_Sheet.html
  - OWASP Authorization Patterns Cheat Sheet: https://cheatsheetseries.owasp.org/cheatsheets/Authorization_Patterns_Cheat_Sheet.html
  - OWASP ASVS 5.0 V8 Authorization: https://github.com/OWASP/ASVS/blob/master/5.0/en/0x17-V8-Authorization.md

## `S2-AUTHZ-F01` Phase 2 Addendum (`2027-01-02`, Local Verification)

- **Scope (`Implementation Completed Locally — Pending Independent Review & Full CI`):** `PORTAL-F05` remediated locally in `PlatformMerchantAccountService` (`src/RetailFlow.Infrastructure/Stores/PlatformMerchantAccountService.cs`) by making `ICurrentActorAccessor` non-nullable/required in the constructor (`ArgumentNullException.ThrowIfNull`) and enforcing `RequireActivePlatformAdminAsync` in `ListAsync` and `GetByIdAsync` before any `MerchantAccounts` or `Stores` database read, and added `u.IdentityCategory == IdentityCategory.PlatformAdmin` in `MerchantGovernanceAuthorization.IsActivePlatformAdminAsync`.
- **Verification:** `dotnet build RetailFlow.slnx -c Release` (`0` Errors; `0` warnings in `src/` and `IntegrationTests`; `4` pre-existing `CS0618` warnings in `RetailFlow.Domain.UnitTests/MerchantInvitationTests.cs`), `RetailFlow.Domain.UnitTests` (`138/138`), and targeted LocalDB SQL integration tests (`PortalF05PlatformMerchantAccountAuthzTests` + `IsActivePlatformAdminAsync` callers). Full CI, Playwright E2E, and Security gates on the new changes remain pending.
- **Decision Status:** `OD-5` remains **`Proposed — Pending Owner Decision`** (not auto-accepted). GitHub Actions CI on the implementation commit remains pending until push/PR.
