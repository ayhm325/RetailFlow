# ADR-023: F-01 Service-Layer Actor Authorization Boundary & Governance Boundaries

**Status:** Proposed — Pending Owner Decision (`OD-1` through `OD-5` are **not** self-approved)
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

## Proposed Decisions (`OD-1` through `OD-5` — Pending Owner Approval)

| ID | Topic | Proposed Decision | Status |
|---|---|---|---|
| `OD-1` | PlatformAdmin separation from Merchant Membership Services | Reject `ActorKind.PlatformAdmin` in merchant-only `MerchantMembershipService` and `StoreMembershipService`; PlatformAdmin operations use separate controlled workflows (`AuthService` / future central governance endpoints). | **Accepted — Project Owner Approved (`2026-12-30`)** |
| `OD-2` | Owner vs. Founding Owner authorization boundaries | Evaluate active `MerchantAccount` `Owner` membership **before** Founding Owner governance checks (`H-04`) so `Member`/`Admin` callers receive uniform `Forbidden` instead of `founding_owner_required` or `founding_owner_designation_missing`. | **Proposed — Pending Owner Decision** |
| `OD-3` | StoreManager delegation & self-target restrictions | Non-Founding-Owner `StoreManager` actors may only manage `StoreStaff` targets on the assigned store (checking **both** `existingTargetRole` and requested `targetRole`, `H-01`), must hold an `L5 Shared` lock on their own active `StoreManager` membership (`H-03`), and are barred from self-targeting. | **Proposed — Pending Owner Decision** |
| `OD-4` | `F-01b` scope separation | Defer `PlatformStoreService` (`SuspendStoreAsync`, `*MerchantInvitationAsync`) and `AuthService.DeactivateUserAsync` to a separate `F-01b` work package to keep `F-01-R1` bounded and auditable. | **Proposed — Pending Owner Decision** |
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
  - `F-01b` (`PlatformStoreService`, `AuthService.DeactivateUserAsync`) remains out of scope and pending separate remediation.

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
