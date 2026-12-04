# Phase 7.1 — Implementation Readiness & Execution Sequencing

> [!NOTE] Reconciled Status (2026-12-04)
> This historical planning and gate-tracking document is preserved as an engineering record. For current implemented schema, 21 EF Core migrations (including `WP04`, `WP03`, `WP05M`, and `20261204191035_AddBackendIntegrityAndIndexes`), and 35 physical foreign keys on branch `feature/wp-b-supply-chain` (`1a20b7a6d95e46837a7afdd270742c3213be1dcd`), see [Database-Architecture.md](./Database-Architecture.md), [Data-Dictionary.md](./Data-Dictionary.md), and [EF-Migrations.md](./EF-Migrations.md).

- **Project:** RetailFlow
- **Repository:** `ayhm325/RetailFlow`
- **Local Worktree:** `C:\Users\ayhm3\source\RetailFlow`
- **Reviewed Remote Baseline:** `main` @ `17d2882a521b5e6ac439ad9a11ac8bf7e922f956`
- **Framework:** .NET 10 / ASP.NET Core Identity 10 / EF Core `10.0.15` / SQL Server
- **Task Tier:** Tier 3 — Identity, tenant isolation, transaction/concurrency, and database migrations
- **Document Status:** `ENGINEERING PLAN REVIEWED — READY FOR OWNER GATE DECISIONS`
- **Implementation Approval:** `PARTIALLY GRANTED — Per-Gate Only (T0, A1–A4, B, C1, C2 [M2 creation/disposable validation only], D, C3 [M3 creation/disposable validation only; approved 2026-12-03])`
- **Target-Environment Deployment Approval:** `NOT GRANTED (Gate E remains explicitly unapproved for all target environments)`
- **Last Review:** 28 November 2026 (progress synced 2026-12-03)
- **Current Execution Progress (Updated 2026-12-03):** `WP-00` (`Gate T0`), `WP-01`, `WP-04` (`M1`, PR `#19`, `b524e2a`), `WP-05` (PR `#21`, `a3cd862`), `WP-02` (PR `#22`, `a7d1287`), `WP-03` (`M2`: `20261202081232_WP03_AddSessionAndUserForeignKeys`, `Gate C2` creation/disposable validation only, PR `#23`, `476ed12`), and `WP-06B` (completed with distinct-idempotency-key concurrency closure in PR `#24`, `aec6765`) are **merged into `main` and CI-verified on SQL Server 2022**. Owner approved `Gate C3` on 2026-12-03 for **M3 creation and disposable SQL Server validation only** (`feature/wp05m-checkout-order-fk`). `Gate E` remains **NOT GRANTED** for every target environment.

> This document is an implementation specification and approval map. It does not claim that proposed code, tests, or migrations already exist or have passed. Each implementation package remains blocked until its named gate is explicitly approved. Gate E is always a separate approval for a specific target environment and migration set.

---

## 1. Executive Summary

Phase 7.1 converts the verified Phase 7.0 relationship audit into a dependency-ordered execution plan. The plan contains **9 core Work Packages** (`WP-00`, `WP-01`, `WP-02`, `WP-03`, `WP-04`, `WP-06A`, `WP-05`, `WP-06B`, `WP-05M`), **2 deferred optional packages** (`WP-07`, `WP-08`), **3 ordered EF Core migrations** (`M1`, `M2`, `M3`), independent approval gates (`Gate T0`, `Gate A1–A4`, `Gate B`, `Gate C1–C3`, `Gate D`, `Gate E`), and **72 planned functional/security/migration acceptance scenarios**:

- 33 Identity, claims, role, and session lifecycle scenarios.
- 2 Cart archive and referential-integrity scenarios.
- 13 Checkout transaction, lease, concurrency, and failure scenarios.
- 24 migration and migration-chain scenarios.

The 72 scenarios are a **planned acceptance matrix**. Their presence here is not evidence that matching xUnit methods already exist or have passed. The implementation agent must map each scenario to existing tests, reuse or refactor where appropriate, add only missing coverage, and report actual RED/GREEN evidence against the exact commit.

### Stop-the-line prerequisite discovered in the actual test fixture

`CatalogSqlTestFixture` in `tests/RetailFlow.Api.IntegrationTests/PublicStoreCatalogIntegrationTests.cs` currently:

1. Reads the general application variables `RETAILFLOW_CONNECTION` and `ConnectionStrings__RetailFlow`.
2. Falls back locally to `Server=.;Database=RetailFlowProduct;...`.
3. Calls `Database.MigrateAsync()` in `InitializeAsync()`.
4. Does not provision/drop a unique database in the fixture lifecycle; `DisposeAsync()` disposes the `WebApplicationFactory`, while `DeleteStoresAsync()` deletes only the rows associated with explicitly supplied store IDs.

The current `.github/workflows/ci.yml` separately provisions an ephemeral SQL Server Docker container and deletes that container at the end of the CI job. That CI-level isolation is verified and must be preserved. The local fallback, however, can target a persistent developer `RetailFlowProduct` database. **No Phase 7 integration/migration test may be run locally until `WP-00` establishes a test-only connection and disposable database isolation.**

### Execution order at a glance

1. Approve and implement `WP-00` test-database isolation (`Gate T0`).
2. Approve the architecture decisions (`Gate A1–A4`) relevant to the selected workstream.
3. Approve implementation for Identity (`Gate B`) or Checkout (`Gate D`) separately.
4. Create and validate migrations only on disposable SQL Server databases (`Gate C1–C3`).
5. Run target-only prechecks, obtain a separate `Gate E` approval naming the environment/binary/migrations, then deploy.

---

## 2. Baseline, Evidence, and Source-of-Truth Rules

### 2.1 Baseline

- The code reviewed through the GitHub repository connector is from remote `main` at `17d2882a521b5e6ac439ad9a11ac8bf7e922f956`.
- The user-provided Phase 7.1.4 report states the local worktree was on `main` at the same baseline, with local documentation changes only. That local `git status` was **reported by the user/agent and was not independently executed by this review**.
- Before every implementation package, the coding agent must inspect the actual local worktree, confirm its `HEAD`, preserve unrelated modifications, and stop on source drift. The remote source baseline is not a substitute for checking local files.

### 2.2 Actual source reviewed

The following files were inspected on the remote baseline; file links are pinned to the reviewed commit:

| Area | Actual source files | Verified observation |
|---|---|---|
| Ticket/session lifecycle | [`SqlSessionTicketStore.cs`](https://github.com/ayhm325/RetailFlow/blob/17d2882a521b5e6ac439ad9a11ac8bf7e922f956/src/RetailFlow.Api/Auth/SqlSessionTicketStore.cs), [`RetailFlowCookieEvents.cs`](https://github.com/ayhm325/RetailFlow/blob/17d2882a521b5e6ac439ad9a11ac8bf7e922f956/src/RetailFlow.Api/Auth/RetailFlowCookieEvents.cs), [`ProductHostExtensions.cs`](https://github.com/ayhm325/RetailFlow/blob/17d2882a521b5e6ac439ad9a11ac8bf7e922f956/src/RetailFlow.Api/Hosting/ProductHostExtensions.cs) | `ITicketStore` is singleton; scoped Identity accessor exists; `StoreAsync` does not establish scope or revalidate the user; claim parsing has permissive fallbacks; cookie validation has deliberate branches that skip Security Stamp validation. |
| Identity and roles | [`DependencyInjection.cs`](https://github.com/ayhm325/RetailFlow/blob/17d2882a521b5e6ac439ad9a11ac8bf7e922f956/src/RetailFlow.Infrastructure/DependencyInjection.cs), [`ScopedUserStore.cs`](https://github.com/ayhm325/RetailFlow/blob/17d2882a521b5e6ac439ad9a11ac8bf7e922f956/src/RetailFlow.Infrastructure/Identity/ScopedUserStore.cs), [`AuthService.cs`](https://github.com/ayhm325/RetailFlow/blob/17d2882a521b5e6ac439ad9a11ac8bf7e922f956/src/RetailFlow.Infrastructure/Identity/AuthService.cs), [`RetailFlowClaimsPrincipalFactory.cs`](https://github.com/ayhm325/RetailFlow/blob/17d2882a521b5e6ac439ad9a11ac8bf7e922f956/src/RetailFlow.Infrastructure/Identity/RetailFlowClaimsPrincipalFactory.cs) | Custom `ScopedUserStore` is registered; no custom `ScopedRoleStore` is registered; role resolution currently prioritizes roles instead of rejecting multiple role memberships. |
| Relational model | [`IdentityConfiguration.cs`](https://github.com/ayhm325/RetailFlow/blob/17d2882a521b5e6ac439ad9a11ac8bf7e922f956/src/RetailFlow.Infrastructure/Persistence/Configurations/IdentityConfiguration.cs), [`CartConfiguration.cs`](https://github.com/ayhm325/RetailFlow/blob/17d2882a521b5e6ac439ad9a11ac8bf7e922f956/src/RetailFlow.Infrastructure/Persistence/Configurations/CartConfiguration.cs), [`CheckoutRequestConfiguration.cs`](https://github.com/ayhm325/RetailFlow/blob/17d2882a521b5e6ac439ad9a11ac8bf7e922f956/src/RetailFlow.Infrastructure/Persistence/Configurations/CheckoutRequestConfiguration.cs), [`OrderConfiguration.cs`](https://github.com/ayhm325/RetailFlow/blob/17d2882a521b5e6ac439ad9a11ac8bf7e922f956/src/RetailFlow.Infrastructure/Persistence/Configurations/OrderConfiguration.cs), [`RetailFlowDbContext.cs`](https://github.com/ayhm325/RetailFlow/blob/17d2882a521b5e6ac439ad9a11ac8bf7e922f956/src/RetailFlow.Infrastructure/Persistence/RetailFlowDbContext.cs) | Existing principal alternate keys exist; the three candidate relationships from Phase 7.0 are still absent from the model. |
| Checkout and maintenance | [`CheckoutService.cs`](https://github.com/ayhm325/RetailFlow/blob/17d2882a521b5e6ac439ad9a11ac8bf7e922f956/src/RetailFlow.Infrastructure/Orders/CheckoutService.cs), [`MaintenanceBackgroundService.cs`](https://github.com/ayhm325/RetailFlow/blob/17d2882a521b5e6ac439ad9a11ac8bf7e922f956/src/RetailFlow.Api/Hosting/MaintenanceBackgroundService.cs), [`CheckoutRequest.cs`](https://github.com/ayhm325/RetailFlow/blob/17d2882a521b5e6ac439ad9a11ac8bf7e922f956/src/RetailFlow.Domain/Orders/CheckoutRequest.cs) | `CheckoutRequest` completion is fenced by `ClaimToken`/status/lease; the current completion update sets `OrderId` before the new `Order` is saved; rollback currently receives the HTTP request cancellation token. |
| Test infrastructure | [`PublicStoreCatalogIntegrationTests.cs`](https://github.com/ayhm325/RetailFlow/blob/17d2882a521b5e6ac439ad9a11ac8bf7e922f956/tests/RetailFlow.Api.IntegrationTests/PublicStoreCatalogIntegrationTests.cs), [`CheckoutIdempotencyExpirationTests.cs`](https://github.com/ayhm325/RetailFlow/blob/17d2882a521b5e6ac439ad9a11ac8bf7e922f956/tests/RetailFlow.Api.IntegrationTests/CheckoutIdempotencyExpirationTests.cs), [`CheckoutLeaseAndCookieScopeTests.cs`](https://github.com/ayhm325/RetailFlow/blob/17d2882a521b5e6ac439ad9a11ac8bf7e922f956/tests/RetailFlow.Api.IntegrationTests/CheckoutLeaseAndCookieScopeTests.cs) | The SQL fixture's local fallback can target the persistent development database. Existing tests already use `DbTransactionInterceptor` for commit-failure/acknowledgement simulations; no production transaction-fault hook is present. |
| CI SQL lifecycle | [`.github/workflows/ci.yml`](https://github.com/ayhm325/RetailFlow/blob/17d2882a521b5e6ac439ad9a11ac8bf7e922f956/.github/workflows/ci.yml) | CI starts an ephemeral SQL Server Docker container and removes it with an `if: always()` cleanup step. Its current test connection still uses the `RetailFlowProduct` database inside that ephemeral container. |

### 2.3 Database audit evidence (Phase 7.0)

The Phase 7.0 read-only audit reports:

- EF runtime model: 26 entity types, 28 foreign keys, 8 alternate keys, zero shadow foreign keys, and one shadow `FulfillmentAttemptItem.RowVersion` property.
- Local development database `RetailFlowProduct` on SQL Server instance `Ayhm`: 28 physical foreign keys; all enabled and trusted; exact 28:28 parity with the EF model.
- Seven existing cascade relationships (six ASP.NET Identity child relationships plus `Carts -> CartItems`); the remaining 21 are `NO_ACTION`/EF `Restrict`.
- The audited database contained no representative user/transactional rows (the eight seeded currencies were present). Therefore, all zero-result orphan checks are **`Not Verified — No Representative Rows`**. They do not demonstrate populated-data integrity and cannot replace target-environment prechecks.
- `SessionTickets.UserId` currently lacks a dedicated index although session revocation deletes tickets by `UserId`.

Source: `doc/05-data/Relationship-Integrity-Audit.md`, especially Sections 3–8 and 10–13. The audit was read-only; its database observations apply only to the named local development database at the audit time.

### 2.4 Evidence classification

- **Verified Fact:** Directly observed in the pinned production/test source or in the Phase 7.0 evidence report.
- **Recommendation:** A proposed engineering direction supported by the reviewed code and official documentation; still subject to the relevant owner gate.
- **Owner Decision:** A product/security/operational risk acceptance that cannot be silently decided by the implementer.
- **Unverified:** Requires local worktree, populated target data, a test run, or environment evidence not available in this review.

---

## 3. Engineering Decisions and Required Owner Decisions

### A1 — Identity scope inside the singleton ticket-store boundary

**Recommendation:** Use Direction 2. `SqlSessionTicketStore` remains singleton, but each operation that needs Identity data creates a child DI scope, sets the scoped `IIdentityLookupScopeAccessor` to `ForPlatform()` or `ForStore(storeId)`, and only then resolves/uses `UserManager<RetailFlowIdentityUser>` and the scoped store. Do not inject scoped services into the singleton or query `RetailFlowDbContext` without a verified scope where Identity policy requires one.

### A2 — Claims, role membership, and TOCTOU policy

**Recommendation:** Fail closed on malformed, missing, duplicated, or contradictory identity data. Validate against both the ticket and persisted SQL Server state:

- Exactly one non-empty `NameIdentifier` GUID.
- For `Customer`/`MerchantOwner`, exactly one valid non-empty `store_id`; for `PlatformAdmin`, no `store_id` and persisted `StoreId == NULL`.
- Exactly one supported persisted role membership, matching exactly one role claim using the active `IdentityOptions.ClaimsIdentity.RoleClaimType`.
- The active `IdentityOptions.ClaimsIdentity.SecurityStampClaimType` is present exactly once and matches the persisted security stamp.
- The user exists, is active, and is still in the same store/Platform scope.
- Unknown roles must not receive Customer session lifetimes. Both `StoreAsync` and `RenewAsync` must use the same strict validation path.

Reserve `RoleClaimType` for role membership. Guard both user-claim writes and role-claim writes so a user/role claim cannot impersonate a membership claim. Register the custom role store explicitly and prove through DI that `RoleManager.AddClaimAsync` reaches it. Existing database claim collisions must be detected and cause fail-closed ticket issuance.

**Owner Decision A2-D1 — Single-role cardinality enforcement:** `AspNetUserRoles` is structurally a many-to-many Identity table. Code can reject additional role assignments and ticket issuance can reject multi-role users, but out-of-band SQL/admin writes and concurrent writes can bypass an application-only guard. Decide whether to add a database uniqueness constraint/index on `AspNetUserRoles.UserId` (only if no user may ever legitimately have multiple roles) or accept application enforcement plus fail-closed detection. No new unique database constraint is authorized by this plan until this decision is approved and separately modeled/tested.

**Owner Decision A2-D2 — Session-store TOCTOU:** User and security-stamp verification followed by session-ticket persistence is not an atomic guarantee against a concurrent security change. Eligible protected cookie paths call Identity's Security Stamp validation; the current cookie-event branches for public/unscoped or scope-mismatch requests intentionally skip that validator, so do not describe `ValidationInterval = TimeSpan.Zero` as validation on every request. Choose either:

1. Accept the residual race with explicit documentation and rely on the next eligible scoped authorization path to reject a stale principal; or
2. Commission a separate design for stronger serialization/locking around membership/security-stamp changes and session issuance.

The plan recommends documenting the bounded residual rather than introducing speculative locking. This decision must be explicit before Gate B implementation.

### A3 — Cart/product composite FK

**Recommendation:** `CartItems(StoreId, ProductId) -> Products(StoreId, Id)` with `DeleteBehavior.Restrict` and `IX_CartItems_StoreId_ProductId`. `Products` already has `AK_Products_StoreId_Id`. Restrict preserves cart rows when products are archived and avoids a cascade path through `Stores -> Carts -> CartItems`.

### A4 — Checkout transaction ordering and rollback

**Recommendation:** Preserve the single `ReadCommitted` transaction and lease fencing, but save the new `Order`, `OrderItems`, inventory reservation changes, and cart deletions before updating the `CheckoutRequest` to `Completed` with its `OrderId`. Keep the final `ExecuteUpdateAsync` predicate fenced by claim ID, claim token, status, and unexpired lease. A zero-row result must roll back all preceding writes with a bounded token independent from the HTTP cancellation token, then reconcile in a genuinely fresh DI scope/`DbContext`.

### Migration ordering

The migration aliases are intentionally `M1 -> M2 -> M3` and must be scaffolded serially on the same branch/snapshot in that order. Do not generate migrations concurrently against divergent snapshots. M1, M2, and M3 each require their own migration tests and target deployment approval.

### Deferred items

- **Option 2 — `AK_AspNetUsers_StoreId_Id`:** Not approved. A nullable `StoreId` for PlatformAdmin makes the proposed key design non-trivial and requires a separate ADR if revisited.
- **WP-07:** Optional indexes remain deferred until query workload/Query Store evidence supports them.
- **WP-08:** Removal of `AK_OrderItems_StoreId_Id` remains deferred; no cleanup is bundled into these integrity/security changes.

---

## 4. Work Package Definitions

### WP-00 — SQL Integration Test Isolation (Mandatory Prerequisite)

| Field | Content |
|---|---|
| **Objective** | Make every Phase 7 SQL integration/migration test target an explicitly provisioned disposable SQL Server database, never a developer or production Product database by accidental fallback. |
| **Actual Evidence** | `CatalogSqlTestFixture` in `tests/RetailFlow.Api.IntegrationTests/PublicStoreCatalogIntegrationTests.cs`: uses `RETAILFLOW_CONNECTION`, then `ConnectionStrings__RetailFlow`, then falls back to `Server=.;Database=RetailFlowProduct`; `InitializeAsync()` runs `Database.MigrateAsync()`; `DisposeAsync()` only disposes the host; no unique DB is dropped. `.github/workflows/ci.yml` currently provisions an ephemeral SQL Server Docker container and removes it at job end. |
| **Proposed Changes** | (1) Remove fallback to general application connection variables and the local `RetailFlowProduct` default. (2) Require both `RETAILFLOW_TEST_SQLSERVER_CONNECTION` and `RETAILFLOW_TEST_SQLSERVER_EXPECTED_DATA_SOURCE`. Parse the connection with `Microsoft.Data.SqlClient.SqlConnectionStringBuilder`; require `InitialCatalog == master` and compare `DataSource` against the explicitly configured expected value using a documented normalization rule. Missing/mismatched expected DataSource must fail fast; do not infer that a server is safe merely because its catalog is `master`. The SQL principal must have only the permissions needed to create/drop databases on the dedicated test SQL Server. (3) Generate a random, allow-listed database name per fixture instance (for example `RetailFlowTest_<guid>`); verify the name against a strict identifier pattern, create it from `master`, and record explicit ownership only after successful creation. Never drop a database merely because its name has the expected prefix. (4) Build a second connection string whose initial catalog is that owned database; inject it into every fixture `DbContext`, `WebApplicationFactory`, hosted service, and test helper. (5) On disposal, stop/dispose the host and contexts first, clear only the owned database connection pool as appropriate, then from `master` execute `ALTER DATABASE [owned-name] SET SINGLE_USER WITH ROLLBACK IMMEDIATE` and `DROP DATABASE [owned-name]` in one autocommit batch. Never use a caller-supplied DB name for destructive cleanup; SQL Server requires `DROP DATABASE` outside an explicit/implicit transaction. (6) Configure CI to pass the test-only `master` connection while retaining its ephemeral SQL Server container lifecycle. Keep the CI migration smoke-test DB separate from each xUnit fixture DB. (7) Migration tests use separately owned disposable databases at exact predecessor states; tests must not share partially migrated state or run concurrently against the same migration DB. (8) Fail fast when the test connection or expected DataSource is absent, the actual DataSource differs from the explicitly configured expected value, or the initial catalog is not `master`. Never log credentials/connection strings. |
| **Expected Files** | `tests/RetailFlow.Api.IntegrationTests/PublicStoreCatalogIntegrationTests.cs` (fixture), migration-test fixture/helper files as identified locally, `.github/workflows/ci.yml`. |
| **Database Impact** | Test infrastructure only. Creates/drops uniquely named disposable test databases. No Product/development/production database schema or data is to be modified by this package. |
| **Dependencies** | `Gate T0` before any Phase 7 SQL integration/migration test is run locally. The current ephemeral CI SQL Server container is retained. |
| **Risk** | **Critical** — the current local fallback can migrate a persistent developer database. |
| **Verification** | Eight harness checks (separate from the 72 functional scenarios): (1) missing test connection fails fast; (2) missing or mismatched expected DataSource fails fast; (3) any initial catalog other than `master` (including Product/production) is rejected; (4) fixture creates a uniquely named database from `master`; (5) concurrent fixtures use distinct names; (6) all host/DbContext/worker connections resolve to the owned database (`SELECT DB_NAME()`); (7) disposal drops only the database actually created by that fixture and leaves unrelated databases untouched; (8) failed initialization cleans up only a database this fixture successfully created. Also verify migration-test databases are independently created at the correct predecessor migration. |
| **Acceptance Criteria** | No test path can silently fall back to `RetailFlowProduct` or a runtime app connection; every application/test context uses only the fixture-owned database; the fixture can drop only a database it created and owns; parallel fixture instances do not share a database; CI still starts/stops its ephemeral SQL Server; the Product migration smoke test is separate from xUnit fixture DBs; migration tests can create predecessor-state DBs independently. |
| **Rollback** | Revert only test-fixture/CI test-isolation changes. Do not restore the unsafe local fallback. If CI provisioning fails, stop tests and repair provisioning; do not point tests at Product DB. |
| **Owner Approval** | **Required — Gate T0** (test harness + CI configuration only; no production code/database authorization). |
| **Evidence Gaps** | Local Windows SQL Server permission model and cleanup behavior must be validated by the coding agent. CI service/container execution must be checked after the change. |

### WP-01 — Identity Scope & Session Issuance

| Field | Content |
|---|---|
| **Objective** | Establish the verified Identity scope in the ticket store's child DI scope before any scoped Identity lookup. |
| **Actual Evidence** | `ProductHostExtensions.cs` registers `ITicketStore` as Singleton; `DependencyInjection.cs` registers `IIdentityLookupScopeAccessor` as Scoped; `ScopedUserStore.RequireCurrentScope()` rejects an unset scope. `SqlSessionTicketStore.StoreAsync()` currently uses a child scope but resolves `RetailFlowDbContext` directly and inserts a ticket without setting the Identity scope or resolving/revalidating the user. |
| **Proposed Changes** | Parse the canonical principal identity first; establish `ForPlatform()`/`ForStore(storeId)` in the child scope; resolve `UserManager<RetailFlowIdentityUser>` only after setting scope; verify user existence, `IsActive`, persisted StoreId, persisted supported role, and security stamp before storing. Reuse the same strict validation helper in `RenewAsync` so renewal cannot extend a ticket that no longer matches persisted identity state. Keep ticket persistence and validation inside the scoped boundary; log only safe reason categories. |
| **Expected Files** | `src/RetailFlow.Api/Auth/SqlSessionTicketStore.cs`; tests in Identity integration test files identified from the actual local tree. |
| **Database Impact** | No migration. Read-only user/role validation plus existing `SessionTickets` insert/update/delete. |
| **Dependencies** | `WP-00`, `Gate A1`, `Gate A2` and explicit TOCTOU decision A2-D2; `Gate B` for implementation. Coordinate with WP-02. |
| **Risk** | **High** — affects all session issuance and renewal paths. |
| **Tests** | Section 7.1: child-scope #24; session lifecycle #25–#33; invalid identity/session cases #1–#23. |
| **Acceptance Criteria** | Scope is set before `UserManager` access; invalid/missing/deleted/inactive/moved users and stale stamps are rejected; renewal cannot extend invalid sessions; all 33 Identity scenarios pass with fresh-context persistence assertions; existing PlatformAdmin enrollment and MFA session behavior remains intact. |
| **Rollback** | Revert the `SqlSessionTicketStore` implementation only after verifying no schema dependency was introduced. |
| **Owner Approval** | **Required** (`Gate A1` + approved `Gate A2-D2` + `Gate B`). |
| **Evidence Gaps** | Runtime tests and local Identity integration fixture compatibility. |

### WP-02 — Identity Claims, Role Store & Security Validation

| Field | Content |
|---|---|
| **Objective** | Enforce canonical role-membership claims (Store users may hold `Customer`, `MerchantOwner`, or both; `PlatformAdmin` remains isolated) and fail-closed pre-Authorization validation of persisted Identity state. |
| **Actual Evidence** | `SqlSessionTicketStore` falls back to `Guid.Empty` for invalid/missing NameIdentifier, maps invalid `store_id` to null, and defaults unknown roles to Customer lifetimes. `AuthService.ResolveSingleStoreRole()` returns a preferred role rather than rejecting multi-role membership. `ScopedUserStore.AddClaimsAsync`/`ReplaceClaimAsync` enforce scope but do not reserve the configured `RoleClaimType`. DI registers `ScopedUserStore` but no custom `IRoleStore`/`ScopedRoleStore`. |
| **Proposed Changes** | (1) Enforce exact claim cardinality and role/DB parity using configured Identity claim-type options rather than hard-coded claim-type assumptions. (2) Make `GetLifetimes` fail closed for zero, multiple, or unsupported roles. (3) Change `ResolveSingleStoreRole` to reject multiple distinct persisted roles rather than prioritize one. (4) Guard every `ScopedUserStore` user-claim mutation path (`AddClaimsAsync`, `ReplaceClaimAsync`, `RemoveClaimsAsync`, and `RemoveClaimAsync`) against the reserved role claim type; do not leave a mutation-method bypass. Guard role-claim add/remove paths in `ScopedRoleStore` as well. (5) Add `ScopedRoleStore : RoleStore<RetailFlowIdentityRole, RetailFlowDbContext, Guid>` (confirm the exact generic signature against the installed Identity EF package) and guard role-claim Add/Remove mutations. Register with `.AddRoleStore<ScopedRoleStore>()` after `AddEntityFrameworkStores`. (6) Prove DI resolution and `RoleManager.AddClaimAsync` dispatch route through the custom store. (7) Detect pre-existing role-type collisions on ticket issue/renewal. Document that direct SQL and external administrative tooling bypass application store guards. (8) Implement the approved A2-D1 role-cardinality decision; do not add an unapproved unique index. |
| **Expected Files** | `src/RetailFlow.Api/Auth/SqlSessionTicketStore.cs`, `src/RetailFlow.Infrastructure/Identity/AuthService.cs`, `src/RetailFlow.Infrastructure/Identity/ScopedUserStore.cs`, new `src/RetailFlow.Infrastructure/Identity/ScopedRoleStore.cs`, `src/RetailFlow.Infrastructure/DependencyInjection.cs`, related Identity tests. |
| **Database Impact** | None by default. Any DB-level unique role-membership constraint requires a separate Gate A2-D1 approval, EF model design, migration, and dedicated migration tests. |
| **Dependencies** | `WP-00` + `WP-01` + `Gate A2` + `Gate B`; the A2-D1 database decision must be settled before implementation if a DB constraint is selected. |
| **Risk** | **High** — incorrect claim composition can become privilege/tenant-context confusion. |
| **Tests** | Section 7.1 scenarios #1–#23 plus lifecycle #25–#33; #21 verifies DI and `RoleManager` dispatch. |
| **Acceptance Criteria** | All 33 Identity scenarios (plus pre-Authorization `PersistedRoleClaimCollisionGuard` tests `Corrective_TestA`–`E`) pass on isolated SQL Server; custom `IRoleStore<RetailFlowIdentityRole>` resolves to `ScopedRoleStore`; RoleManager reaches guard; dual Store role (`Customer + MerchantOwner`), `PlatformAdmin` isolation, and role-claim collision cases fail closed; no MFA/session lifecycle regression. |
| **Rollback** | Revert custom store, claim guards, pre-Authorization collision check, and Identity registration; preserve any separately approved schema migration rollback ordering. |
| **Owner Approval** | **Approved & Implemented (`WP-02` on `feature/wp02-identity-claims-role-store`, 2026-12-01):** `Gate A2` (`A2-D1 = Alternative 2` Store users may hold `Customer`, `MerchantOwner`, or both with `MerchantOwner` lifetime priority while `PlatformAdmin` remains isolated; `A2-D2 = Option 1` public unscoped renewal residual accepted + `SecurityStampClaimType` validated in `SqlSessionTicketStore`) + `Gate B` approved. `RemoveClaimAsync` on `UserStore` dropped (nonexistent in Identity EF Core `10.0.15`). Pre-Authorization `PersistedRoleClaimCollisionGuard` check added in `RetailFlowCookieEvents.ValidatePrincipal` before `SecurityStampValidator`. |
| **Evidence Gaps** | **Closed for WP-02 scope:** Merged into `main` (`a7d1287`, PR `#22`) and verified on SQL Server 2022 CI (`Build, SQL Integration & Playwright E2E` jobs `46833369139` / `46833376358` passed) in addition to final local SQL Server 2025 verification (`83/83` WP-02 + session suites, `27/27` domain unit, `395/395` full API integration). |

### WP-03 — Session Referential Integrity (`M2`)

| Field | Content |
|---|---|
| **Objective** | Enforce physical ownership/reference integrity for Identity users and session tickets. |
| **Actual Evidence** | `IdentityConfiguration.cs` currently configures `AspNetUsers` and `SessionTickets` without the candidate Store FKs, `SessionTickets.UserId` FK, or `IX_SessionTickets_UserId`. Existing Phase 7.0 EF/SQL inventory confirms the candidate relationships are absent. |
| **Proposed Changes** | Add `SessionTickets.UserId -> AspNetUsers.Id` (`Cascade`) plus `IX_SessionTickets_UserId`; add nullable `SessionTickets.StoreId -> Stores.Id` (`NoAction`); add nullable `AspNetUsers.StoreId -> Stores.Id` (`Restrict`). Use normal trusted constraint creation (`WITH CHECK` semantics); do not use `NOCHECK`. Separate FKs do **not** enforce `SessionTicket.StoreId == AspNetUser.StoreId`; that remains an application invariant validated by WP-01. |
| **Expected Files** | `src/RetailFlow.Infrastructure/Persistence/Configurations/IdentityConfiguration.cs`, M2 migration + designer, `RetailFlowDbContextModelSnapshot.cs`, migration integration tests. |
| **Database Impact** | Three FKs and one nonclustered `SessionTickets.UserId` index. SQL Server `MATCH SIMPLE` allows nullable StoreId rows, preserving PlatformAdmin's `NULL` StoreId. |
| **Dependencies** | `WP-00`, WP-01, WP-02, `Gate C2`; scaffold only after M1 has been created/validated in the same migration chain. Target deployment requires a separate `Gate E`. |
| **Risk** | **Medium** — existing orphan data or old application behavior may block migration. |
| **Tests** | Section 7.4 M2 scenarios #55–#63. |
| **Acceptance Criteria** | All nine M2 scenarios pass on a disposable DB; PlatformAdmin null StoreId remains valid; hard-delete cascade semantics verified; all three FKs are enabled and trusted; failure scenarios leave no partial/untrusted FK or advanced migration history. |
| **Rollback** | Apply M2 `Down()` only under an approved target rollback plan; verify app compatibility and ticket/user effects first. |
| **Owner Approval** | **Approved & Implemented for Creation/Disposable Validation Only (`WP-03` / `M2` on `feature/wp03-session-referential-integrity`, 2026-12-02):** `Gate C2` approved for **M2 creation and disposable SQL Server validation only**; migration `20261202081232_WP03_AddSessionAndUserForeignKeys` scaffolded after `M1` with `FK_SessionTickets_AspNetUsers_UserId` (`Cascade`), `FK_SessionTickets_Stores_StoreId` (`NoAction`), `FK_AspNetUsers_Stores_StoreId` (`Restrict`), `IX_SessionTickets_UserId`, and EF convention `IX_SessionTickets_StoreId` (no redundant `IX_AspNetUsers_StoreId`). Separate FKs do not enforce `SessionTickets.StoreId == AspNetUsers.StoreId` (app-enforced per `WP-01`/`WP-02`). **`Gate E` remains explicitly unapproved** for any persistent/target environment. |
| **Evidence Gaps** | **Closed for M2 creation/disposable validation:** Merged into `main` (`476ed12`, PR `#23`) and passed SQL Server 2022 CI (`46850071780` & `46850014254`); populated target anti-join precheck counts remain `Not Verified` until `Gate E` precheck. |

### WP-04 — Cart/Product Store Integrity (`M1`)

| Field | Content |
|---|---|
| **Objective** | Enforce `CartItems(StoreId, ProductId) -> Products(StoreId, Id)` using `Restrict` and a supporting index. |
| **Actual Evidence** | `CartConfiguration.cs` has no Product FK; `ProductConfiguration.cs` defines `AK_Products_StoreId_Id`. `MerchantCatalogService` archives products rather than hard-deleting them; `CartService` marks archived products unavailable and Checkout rejects unavailable items. |
| **Proposed Changes** | Add the composite FK with `DeleteBehavior.Restrict` and `IX_CartItems_StoreId_ProductId`. Keep existing `CartItems -> Carts` cascade unchanged. Do not cascade Product deletion into CartItems. Generate M1 and review the generated DDL/SQL before applying it to a disposable DB. |
| **Expected Files** | `src/RetailFlow.Infrastructure/Persistence/Configurations/CartConfiguration.cs`, M1 migration + designer, `RetailFlowDbContextModelSnapshot.cs`, cart/migration tests. |
| **Database Impact** | One composite FK (`NO_ACTION`) plus one nonclustered index on `(StoreId, ProductId)`. |
| **Dependencies** | `WP-00`, `Gate A3`, `Gate C1`; M1 must be the first migration in the Phase 7 migration sequence. Target deployment requires prechecks and a separate `Gate E`. |
| **Risk** | **Low–Medium** — migration can fail if existing rows are orphaned/cross-store; precheck/drain window required. |
| **Tests** | Section 7.2 #34–#35 and Section 7.4 M1 #49–#54. |
| **Acceptance Criteria** | Cart archive behavior is preserved; cross-store/missing Product references fail at SQL Server; all six M1 scenarios pass; FK is enabled and trusted; failed upgrade leaves no partial constraint/history state. |
| **Rollback** | M1 `Down()` drops only the new FK and index. Check compatibility before rollback. |
| **Owner Approval** | **Required** (`Gate A3` + `Gate C1` for creation/testing; `Gate E` separately for target deployment). |
| **Evidence Gaps** | Populated target anti-join counts; local database had no CartItems rows. |

### WP-06A — Checkout Mutation/Fencing Audit (Read-only; Complete)

| Field | Content |
|---|---|
| **Objective** | Inventory all mutation and cleanup paths for `CheckoutRequests` before changing transaction behavior. |
| **Actual Evidence** | Six source paths are recorded below. `MarkCompleted`/`MarkFailed` Domain methods have no callers in the reviewed baseline; repository scan reported no raw SQL or tracked updates mutating `CheckoutRequests`. |
| **Proposed Changes** | None. This package is a read-only source audit. Re-run the inventory if local source differs from the pinned baseline. |
| **Expected Files** | No production files. This document records the evidence. |
| **Database Impact** | None. |
| **Dependencies** | Complete; precedes Gate A4. |
| **Risk** | Low as a read-only activity; findings feed a Critical-risk change. |
| **Tests** | Informs WP-06B; no test claim is made by the audit itself. |
| **Acceptance Criteria** | All six mutation paths and their independent predicates/rows-affected meaning are reviewed against local source before WP-05. |
| **Rollback** | N/A. |
| **Owner Approval** | Not required for read-only audit. |
| **Evidence Gaps** | Local-source drift must be checked before implementation. |

#### 4.1 CheckoutRequest mutation inventory (six paths)

1. **Initial claim insert** — `CheckoutService.AcquireOrClassifyAsync`: insert pending claim under the unique `(StoreId, CustomerId, IdempotencyKey)` key, then detach/retain stable claim identity.
2. **Expired-retention reclaim** — `ExecuteUpdateAsync` fenced by ID, prior `ClaimToken`, retention expiry and lease/status conditions; one affected row means the new generation won.
3. **Lease recovery** — `ExecuteUpdateAsync` fenced by ID/token and expired `InProgress` lease or failed state; one affected row means recovery succeeded.
4. **Completion** — current `CheckoutService` updates OrderId/status under ID + ClaimToken + `InProgress` + unexpired lease. Current code executes this update before `SaveChangesAsync` inserts the Order; WP-05 reverses that write order within the same transaction.
5. **Failure marking** — `ExecuteUpdateAsync` fenced by claim ID + ClaimToken + `InProgress`; do not overwrite another worker's claim.
6. **Maintenance cleanup** — `ExecuteDeleteAsync` restricted to expired candidate IDs and non-active/expired-lease states.

### WP-05 — Checkout Transaction Reordering & Rollback Safety (Code Only)

| Field | Content |
|---|---|
| **Objective** | Make Order creation and CheckoutRequest completion FK-safe and transactionally consistent while preserving lease fencing and idempotency outcomes. |
| **Actual Evidence** | `CheckoutService` begins a `ReadCommitted` transaction, then currently `ExecuteUpdateAsync` sets `CheckoutRequest.OrderId` before `SaveChangesAsync` inserts `Order`/`OrderItems`; the lost-lease branch calls `RollbackAsync(cancellationToken)` with the HTTP token. `DependencyInjection.cs` configures `UseSqlServer(connectionString)` without `EnableRetryOnFailure`. `ExecuteUpdateAsync` bypasses the ChangeTracker and executes immediately. |
| **Proposed Changes** | (1) Keep the explicit `ReadCommitted` transaction. (2) First `SaveChangesAsync` persists Order/OrderItems, tracked Inventory reservations, and CartItem removals inside the transaction. (3) Then execute the fenced `CheckoutRequest` completion update and require exactly one affected row. (4) If zero rows are affected, attempt bounded rollback using an independent timeout token not linked to the request cancellation token. (5) On rollback failure/timeout or commit uncertainty, dispose the transaction and reconcile through a fresh DI scope/DbContext. `RetailFlowDbContext` is constructor-injected and DI-scope-owned in the current service; `CheckoutService` must not dispose that borrowed context itself. Treat the original context as terminal after an uncertain/failed transaction and do not issue further queries or writes through it. If same-scope reuse cannot be excluded, detach/reconcile only affected tracked entities or propose a separately gated context-ownership design. (6) Do not use a stale ChangeTracker after rollback/uncertain outcome; avoid indiscriminate `ChangeTracker.Clear()` if unrelated tracked entities could exist. (7) Do not retry creating Orders/reservations before reconciliation. (8) If `EnableRetryOnFailure` is enabled in a future change, wrap the **entire** manually controlled transaction in `Database.CreateExecutionStrategy().ExecuteAsync`; do not enable retries as part of this package without a separate retry/idempotency analysis. |
| **Expected Files** | `src/RetailFlow.Infrastructure/Orders/CheckoutService.cs`; checkout integration tests. No production `ICheckoutTransactionFaultHook` is proposed. |
| **Database Impact** | None in WP-05. M3 is a separate package after WP-06B. |
| **Dependencies** | `WP-00`, WP-06A, `Gate A4`, `Gate D`. |
| **Risk** | **Critical** — affects orders, reservations, cart state, and idempotency under contention/failure. |
| **Tests** | Section 7.3 #36–#48 (13 scenarios). |
| **Acceptance Criteria** | All 13 checkout scenarios pass; Order is inserted before `CheckoutRequest.OrderId` is set; all completion writes are atomic; lost lease rolls back Order/OrderItems/inventory/cart changes; cancellation does not cancel the independent rollback token; the service never disposes its DI-owned `RetailFlowDbContext` and never reuses a context after an uncertain outcome; unknown commit acknowledgement is reconciled without duplicate Order/reservation; no timing sleeps. |
| **Rollback** | Revert the CheckoutService code while M3 has not been applied. If M3 is already applied, use the approved deployment rollback sequence; do not run the old binary while the M3 FK is active. |
| **Owner Approval** | **Approved & Implemented (`WP-05`, merged in `a3cd862` / PR `#21`):** `Gate A4` + `Gate D` approved (`WP-05-Architecture-Decision-Addendum.md`). |
| **Evidence Gaps** | **Closed for WP-05 scope:** Merged into `main` (`a3cd862`, PR `#21`) and passed SQL Server 2022 CI. |

#### 4.2 Rollback, ChangeTracker, and uncertain outcomes

1. Stop further writes after the fencing failure or transaction failure.
2. Attempt `RollbackAsync` with a bounded token independent of the HTTP request token. The timeout budget is a bound on the attempt, not a guarantee that the server has rolled back.
3. Treat rollback failure/timeout as an uncertain outcome; do not assume database state from the exception alone.
4. Dispose the transaction. In the current design, `RetailFlowDbContext` is injected and owned by the request DI scope, so `CheckoutService` must not dispose it directly. Treat that context as terminal after rollback/uncertain outcome; do not issue further work through it. If same-scope reuse is possible, detach/reconcile only the affected Order/OrderItem/InventoryItem/CartItem graph (not unrelated tracked entities), or stop and request a separately approved context-ownership design. Never assume CLR entity state was reverted by SQL rollback.
5. Reconcile from a new DI scope and a fresh `DbContext`, with a bounded reconciliation timeout.
6. Return `Replayed`, `ConcurrentInFlight`, or a transient failure only after the persisted state has been classified. Never create a second Order or reservation before reconciliation.

### WP-06B — Post-Implementation Checkout Verification

| Field | Content |
|---|---|
| **Objective** | Prove the WP-05 transaction behavior under deterministic lease contention, cancellation, rollback-interceptor failure, and post-commit acknowledgement loss. |
| **Actual Evidence** | `ICheckoutFinalizationHook` is called before `BeginTransactionAsync`; it cannot prove a lease was lost after the first transactional `SaveChangesAsync`. Existing `CheckoutIdempotencyExpirationTests` already defines `PostCommitExceptionInterceptor` and `CommitThrowingInterceptor` using `DbTransactionInterceptor`, and has a test `DbContext` interceptor-construction helper. |
| **Proposed Changes** | Use existing `ICheckoutFinalizationHook` only for the pre-transaction coordination scenarios #36–#41. For #42–#43, create a test-only `DbCommandInterceptor` that overrides both `ReaderExecutingAsync` and `NonQueryExecutingAsync`, filters for the exact final `UPDATE` targeting `CheckoutRequests`, and executes once. Inject it into the `RetailFlowDbContext` passed directly to `CheckoutService` using the same `DbContextOptionsBuilder.AddInterceptors` pattern already present in `CheckoutIdempotencyExpirationTests.CreateDbContextWithInterceptor`. The interceptor must first record that the first transactional `SaveChangesAsync` completed; then, using an independent connection/context with no shared transaction/interceptor, update the target claim's `ClaimToken` and lease generation using a compare-and-set predicate on claim ID, old token, and `InProgress` status, assert exactly one row changed, and only then allow the original fenced SQL command to continue. Confirm the original update affects zero rows. If provider behavior, transaction locks, or callback ordering prevents this deterministic interleaving, stop and redesign the test; do not weaken the assertion or use sleeps. For #43, additionally use `DbTransactionInterceptor.TransactionRollingBackAsync` (which EF Core invokes just before provider `RollbackAsync`) to cancel the HTTP request CTS at that precise boundary; record both tokens and assert the HTTP token is cancelled while the bounded rollback token delivered to the interceptor/provider remains uncancelled. For #44, a test-only `TransactionRollingBackAsync` interceptor throws before the provider rollback call; assert disposal and fresh-context reconciliation. This is an interceptor-injected pre-provider failure only, not proof of a real network partition, provider rollback failure, or SQL Server outage. For #45, reuse the existing `PostCommitExceptionInterceptor.TransactionCommittedAsync` to simulate the application observing an exception after the provider has committed. Do not add a new production transaction-fault interface solely for tests. |
| **Expected Files** | `tests/RetailFlow.Api.IntegrationTests/CheckoutLeaseAndCookieScopeTests.cs`, `tests/RetailFlow.Api.IntegrationTests/CheckoutIdempotencyExpirationTests.cs`, shared disposable SQL fixture from WP-00 if needed. |
| **Database Impact** | Isolated disposable SQL Server test databases only. |
| **Dependencies** | `WP-00` and WP-05; all #36–#48 pass before Gate C3/M3 preparation. |
| **Risk** | **High**. |
| **Tests** | Section 7.3 #36–#48: 10 SQL-backed integration/concurrency scenarios (#36–#42 and #46–#48) plus 3 deterministic interceptor-fault/cancellation scenarios (#43–#45). |
| **Acceptance Criteria** | 13/13 scenarios pass with fresh-context assertions; no `Thread.Sleep`; #43 verifies the independent rollback token is not cancelled after the request token is cancelled; #44 accurately reports interceptor-injected failure; #45 confirms read-after-commit reconciliation and no duplicate writes. |
| **Rollback** | Test-only changes can be reverted independently; no production fault-injection seam is introduced. |
| **Owner Approval** | **Approved & Completed (`WP-06B`, merged in `a3cd862` / PR `#21` and closed in `aec6765` / PR `#24`):** `Gate D` approved. |
| **Evidence Gaps** | **Closed for WP-06B scope:** Deterministic interceptor, cancellation, rollback-failure, and post-commit reconciliation scenarios (`#36–#48`) verified in PR `#21` (`a3cd862`), plus concurrent distinct-idempotency-key same-cart test (`ConcurrentDistinctIdempotencyKeys_OnSameCart_CreatesAtMostOneOrder`, commit `a0446ed` / PR `#24`, merge `aec6765`) passed locally (`1/1` focused, `27/27` domain unit, `11/11` isolated checkout/failed-delivery rerun, `406/407` full local run with 1 unrelated intermittent `FailedDelivery` transient failure) and passed SQL Server 2022 CI (`47069394823` push & `47072021811` PR). |

### WP-05M — M3 Migration Preparation (After WP-05/WP-06B)

| Field | Content |
|---|---|
| **Objective** | Add `CheckoutRequests(StoreId, OrderId) -> Orders(StoreId, Id)` with `Restrict` after the application write order has been corrected and proven. |
| **Actual Evidence** | `CheckoutRequestConfiguration.cs` currently has no composite Order FK; `OrderConfiguration.cs` already defines `AK_Orders_StoreId_Id`; `OrderId` is nullable for non-completed requests. |
| **Proposed Changes** | Configure the composite FK to the existing alternate key; generate M3 only after M1/M2 are already represented in the same model snapshot; retain the EF Core 10 convention-generated composite index `IX_CheckoutRequests_StoreId_OrderId` covering the new FK properties; inspect generated C#/SQL; test upgrade, valid completed checkout, nullable OrderId states, pre-existing orphan/cross-store rows, trusted FK state, runtime enforcement, and Down/re-upgrade on isolated databases. |
| **Expected Files** | `src/RetailFlow.Infrastructure/Persistence/Configurations/CheckoutRequestConfiguration.cs`, M3 migration + designer, `RetailFlowDbContextModelSnapshot.cs`, migration tests. |
| **Database Impact** | One composite FK (`NO_ACTION`) on `(StoreId, OrderId)` plus EF Core 10 `ForeignKeyIndexConvention` index `IX_CheckoutRequests_StoreId_OrderId` covering both FK properties. This index is a convention-generated relational-model consequence of adding the FK, not a separate WP-07 performance-index selection. When `OrderId` is `NULL`, the optional relationship remains valid for `InProgress`/`Failed` records; when non-null, both StoreId and OrderId must match an Order. |
| **Dependencies** | `WP-00`, WP-04/M1, WP-03/M2, WP-05, WP-06B, `Gate C3`. Target deployment separately requires `Gate E`. |
| **Risk** | **High** — M3 must fail safely on existing orphan/mismatched OrderIds; old CheckoutService binaries must not continue finalizing requests after deployment of M3. |
| **Tests** | Section 7.4 M3 #64–#71 (8 scenarios), plus the full M1→M2→M3 chain scenario #72. |
| **Acceptance Criteria** | All eight M3 scenarios and chain test pass; FK is enabled/trusted; failed DDL leaves no partial FK or migration-history advance; generated SQL reviewed; old binary/background workers are drained before target application; Down-before-binary-revert sequence proven on disposable DB. |
| **Rollback** | Drain the WP-05-compatible application and workers; apply M3 `Down()` only under approved rollback plan; then revert application binary. If `Down()` is unsafe, use a verified restore procedure. Never run old CheckoutService while M3 FK is active. |
| **Owner Approval** | **Gate C3 approved by owner on 2026-12-03** for M3 creation and disposable SQL Server validation only. `Gate E` independently authorizes any named target deployment and remains unapproved. |
| **Evidence Gaps** | Initial CI run (`47077147192`) passed `WP05MMigrationAndLifecycleTests` (`10/10`) and M3 migration apply, but failed `30/417` Product Host tests because `CatalogSqlTestFixture.DeleteStoresAsync` deleted `Orders` before `CheckoutRequests`. Corrective pass updated `DeleteStoresAsync` and `TestA_TemporaryCompositeFk_EnforcesOrderPersistenceBeforeCheckoutRequestCompletion`; local disposable SQL Server 2025 validation passed `10/10` (`WP05MMigrationAndLifecycleTests`), `27/27` (`Domain.UnitTests`), and `416/417` (`Api.IntegrationTests` with 1 unrelated pre-existing `CartConcurrencyTests` SQL 1205 deadlock, which passed `1/1` in isolated rerun). SQL Server 2022 CI re-run is pending commit/push. Target `CheckoutRequests` population remains unknown until an exact target precheck under `Gate E`. |

### WP-07 & WP-08 — Deferred / Optional

- **WP-07 — Optional indexes:** `IX_CheckoutRequests_StoreId_OrderId` and `IX_AspNetUsers_StoreId` remain deferred pending actual query/workload/Query Store evidence. Do not add indexes based only on FK existence.
- **WP-08 — Optional alternate-key cleanup:** `AK_OrderItems_StoreId_Id` removal remains deferred. Confirm all code, database constraints, external integrations, migration compatibility, and rollback path before any removal.

---

## 5. Dependency Graph and Execution Sequence

```mermaid
flowchart TD
  GateT0["Gate T0: Test DB Isolation Approval"] --> WP00["WP-00: Disposable SQL Test Harness"]
  WP00 --> AllTests["All Phase 7 SQL Tests Allowed"]

  GateA1["Gate A1: Identity Scope Direction"] --> GateB["Gate B: Identity Code Approval"]
  GateA2["Gate A2: Claims / Roles / TOCTOU Decisions"] --> GateB
  GateB --> WP01["WP-01: Scoped Ticket Issue + Renewal"]
  WP01 --> WP02["WP-02: Claims / Role Store / SecurityStamp"]
  WP02 --> GateC2["Gate C2: M2 Creation & Disposable Test Approval"]

  GateA3["Gate A3: Cart/Product FK Direction"] --> GateC1["Gate C1: M1 Creation & Disposable Test Approval"]
  GateC1 --> WP04["WP-04: M1 Creation & Disposable Validation"]
  WP04 --> WP03["WP-03: M2 Creation & Disposable Validation"]
  GateC2 --> WP03

  WP06A["WP-06A: Read-only Checkout Audit (Done)"] --> GateA4["Gate A4: Checkout Architecture Approval"]
  GateA4 --> GateD["Gate D: Checkout Code/Test Approval"]
  GateD --> WP05["WP-05: Checkout Reorder & Rollback Safety"]
  WP05 --> WP06B["WP-06B: 13 Checkout Acceptance Scenarios"]

  WP03 --> GateC3["Gate C3: M3 Creation & Disposable Test Approval"]
  WP06B --> GateC3
  GateC3 --> WP05M["WP-05M: M3 Creation & Disposable Validation"]

  WP04 --> PreM1["M1 Target Precheck + Compatibility"]
  WP03 --> PreM2["M2 Target Precheck + Identity Rollout/Drain"]
  WP05M --> PreM3["M3 Target Precheck + WP-05 Rollout/Drain"]
  PreM1 --> GateE1["Gate E: Explicit Target Approval for M1"]
  PreM2 --> GateE2["Gate E: Explicit Target Approval for M2"]
  PreM3 --> GateE3["Gate E: Explicit Target Approval for M3"]
```

**Migration serialization rule:** regardless of parallel code-review activities, EF migration scaffolding must be serialized on the integrated branch: `M1` first, then `M2`, then `M3`, each against the prior migration's resulting model snapshot. M2 requires the Identity code rollout compatible with its constraints; M3 requires the WP-05 checkout binary and draining of incompatible old instances/workers.

**Gate E placement:** Gate E occurs **before** any target-environment migration action. Prechecks, compatibility analysis, backup/restore verification, drain/maintenance planning, and exact binary/migration identification are prepared first; owner approves Gate E; only then may the named target be changed. Gate E does not authorize or precede migration scaffolding/disposable testing.

---

## 6. Pre-Migration Diagnostics and Environment Safeguards

### 6.1 SQL test database safeguards (WP-00)

- Both `RETAILFLOW_TEST_SQLSERVER_CONNECTION` and `RETAILFLOW_TEST_SQLSERVER_EXPECTED_DATA_SOURCE` must be explicitly supplied; missing values fail fast. Parse the connection with `SqlConnectionStringBuilder`, require `InitialCatalog = master`, and compare `DataSource` to the configured expected value using a documented normalization rule.
- Do not fall back to `RETAILFLOW_CONNECTION`, `ConnectionStrings__RetailFlow`, or a hard-coded `RetailFlowProduct` database.
- Create a unique DB name owned by the fixture/run, use it for all `DbContext` and `WebApplicationFactory` connections in that fixture, and drop only that DB during fixture disposal.
- CI may use the existing ephemeral SQL Server container, but its test database must be separate from the Product migration smoke-test database.
- Migration upgrade/failure/Down/re-upgrade tests must each use independently disposable DB state; never share partially migrated state across test scenarios.
- Verify database identity with `SELECT DB_NAME()` and verify the connected `DataSource` matches the expected server. Log only the database name and non-secret server identifier, never credentials or a connection string.

### 6.2 Target-only `SELECT` prechecks

Run these read-only checks against the **exact named target database** before the matching Gate E. They are not executed automatically by EF `Migration.Up()` unless a deployment guard is separately implemented. A non-zero result blocks Gate E until the owner approves remediation. SQL Server constraint creation with validation must independently reject invalid existing rows; the tests must verify that DDL failure does not leave an untrusted/disabled partial FK or incorrectly advance migration history.

- **M1 — CartItems to Products:**

```sql
SELECT COUNT(*) AS OrphanOrCrossStoreCartItems
FROM CartItems AS ci
WHERE NOT EXISTS (
    SELECT 1 FROM Products AS p
    WHERE p.StoreId = ci.StoreId AND p.Id = ci.ProductId
);
```

- **M2 — SessionTickets and Users:**

```sql
SELECT COUNT(*) AS OrphanSessionUserIds
FROM SessionTickets AS st
WHERE NOT EXISTS (SELECT 1 FROM AspNetUsers AS u WHERE u.Id = st.UserId);

SELECT COUNT(*) AS InvalidSessionStoreIds
FROM SessionTickets AS st
WHERE st.StoreId IS NOT NULL
  AND NOT EXISTS (SELECT 1 FROM Stores AS s WHERE s.Id = st.StoreId);

SELECT COUNT(*) AS InvalidUserStoreIds
FROM AspNetUsers AS u
WHERE u.StoreId IS NOT NULL
  AND NOT EXISTS (SELECT 1 FROM Stores AS s WHERE s.Id = u.StoreId);
```

The last query intentionally excludes valid `NULL` StoreId PlatformAdmin users.

- **M3 — CheckoutRequests to Orders:**

```sql
SELECT COUNT(*) AS OrphanOrCrossStoreCheckoutOrderIds
FROM CheckoutRequests AS cr
WHERE cr.OrderId IS NOT NULL
  AND NOT EXISTS (
      SELECT 1 FROM Orders AS o
      WHERE o.StoreId = cr.StoreId AND o.Id = cr.OrderId
  );
```

The query intentionally excludes valid `NULL` OrderId rows. Before M3 target deployment, WP-05-compatible binaries/workers must be active and incompatible old CheckoutService instances drained.

### 6.3 Target deployment evidence

For every Gate E request, attach:

1. Exact target environment/database and migration IDs (not aliases alone).
2. Exact application commit/image/version and compatibility matrix.
3. Precheck SQL output captured at the deployment window, with row counts and remediation evidence.
4. Verified backup/restore or point-in-time recovery evidence appropriate to the target.
5. Drain/maintenance plan, worker inventory, deployment order, and expected lock/downtime impact.
6. Post-deployment checks for `sys.foreign_keys.is_disabled = 0`, `is_not_trusted = 0`, expected FK definitions/actions, migration history, and application smoke tests.
7. Rollback decision tree, including when `Down()` is safe and when restore is required.

---

## 7. Planned Functional, Security, Concurrency, and Migration Acceptance Matrix (72 Scenarios)

**Execution prerequisites:** WP-00 must pass first. All DB-dependent tests use real SQL Server on disposable databases; no EF InMemory. Assertions must inspect final persisted state with a fresh `DbContext`. No `Thread.Sleep`; use deterministic barriers, controllable `TimeProvider`, and test-only EF interceptors. Existing tests must be mapped before new methods are added to avoid duplication.

### 7.1 Identity, Claims, Roles, and Session Lifecycle — 33 scenarios

1. `StoreAsync_MissingNameIdentifier_RejectsTicket` — 0 `SessionTickets`.
2. `StoreAsync_DuplicateNameIdentifier_RejectsTicket` — 0 tickets.
3. `StoreAsync_MalformedNameIdentifier_RejectsTicket` — 0 tickets.
4. `StoreAsync_GuidEmptyNameIdentifier_RejectsTicket` — 0 tickets.
5. `StoreAsync_TenantUserMissingStoreIdClaim_RejectsTicket` — 0 tickets.
6. `StoreAsync_DuplicateStoreIdClaim_RejectsTicket` — 0 tickets.
7. `StoreAsync_MalformedStoreIdClaim_RejectsTicket` — 0 tickets.
8. `StoreAsync_GuidEmptyStoreIdClaim_RejectsTicket` — 0 tickets.
9. `StoreAsync_PlatformAdminWithStoreIdClaim_RejectsTicket` — 0 tickets.
10. `StoreAsync_TenantUserCrossStoreMismatch_RejectsTicket` — 0 tickets.
11. `StoreAsync_ValidSecurityStamp_PersistsSessionTicket` — ticket persisted.
12. `StoreAsync_MissingSecurityStampClaim_RejectsTicket` — 0 tickets.
13. `StoreAsync_DuplicateSecurityStampClaims_RejectsTicket` — 0 tickets.
14. `StoreAsync_StaleSecurityStamp_RejectsTicket` — 0 tickets.
15. `StoreAsync_ZeroDatabaseRoles_RejectsTicket` — 0 tickets.
16. `StoreAsync_MultipleDatabaseRoles_RejectsTicket` — 0 tickets.
17. `StoreAsync_UnsupportedDatabaseRole_RejectsTicket` — 0 tickets.
18. `StoreAsync_PrincipalRoleDoesNotMatchDatabaseRole_RejectsTicket` — 0 tickets.
19. `StoreAndRenewAsync_MissingOrDuplicateRoleClaims_FailClosed` — lifetime resolution fails closed and renewal does not extend an invalid ticket.
20. `UserClaims_RoleClaimTypeMutation_IsRejected` — Add/Replace/Remove reject reserved role claim type through every implemented `IUserClaimStore` mutation path.
21. `RoleClaims_RoleClaimTypeMutation_IsRejected` — DI resolves `ScopedRoleStore`; `RoleManager` Add/Remove claim paths reject reserved claim type.
22. `StoreAsync_PreExistingRoleClaimTypeCollisionInDb_RejectsTicket` — seeded DB collision rejected.
23. `StoreAndRenewAsync_InactiveDeletedOrMovedUser_RejectOrDoNotExtendTicket` — Store rejects; Renew does not extend persisted ticket.
24. `StoreAsync_ChildScopeStartsNull_SetsScopeBeforeUserManager` — child scope starts empty and becomes explicitly scoped before Identity lookup.
25. `CustomerRegistration_AutoSignIn_PersistsStoreTicket` — fresh-context assertion.
26. `MerchantOwner_SignIn_PersistsStoreTicket` — fresh-context assertion.
27. `PlatformAdmin_MfaVerifiedLogin_PersistsPlatformTicket` — StoreId null and `amr=mfa`.
28. `PlatformAdminEnrollment_RestrictedSession_RemainsSupported` — StoreId null; no `amr=mfa` before verification.
29. `MfaLogin_WithAmrMfa_PersistsTicket` — MFA-verified ticket.
30. `EnableTwoFactor_ReissuesMfaVerifiedSession` — fresh context verifies new MFA ticket and revocation.
31. `ConfirmTwoFactorReplacement_RevokesSessionsAndSignsOut` — zero tickets remain.
32. `DisableTwoFactor_RevokesSessionsAndSignsOut` — zero tickets remain.
33. `RegenerateRecoveryCodes_ReissuesSessionAndPreservesMfaState` — new ticket preserves `amr=mfa`.

### 7.2 Cart Archive and Referential Integrity — 2 scenarios

34. `ArchiveProduct_PreservesCartItems_MarksUnavailableInCart_AndRejectsAtCheckout` — CartItem remains; cart DTO marks unavailable; Checkout rejects.
35. `CartItem_CrossStoreOrMissingProduct_IsRejectedByCompositeForeignKey` — SQL Server FK error 547.

### 7.3 Checkout and Concurrency — 13 scenarios

36. `Checkout_ActiveLease_CannotBeStolen` — Worker A lease remains untouched.
37. `Checkout_ExpiredLease_CanBeTakenOver` — exactly one recovery; new ClaimToken.
38. `Checkout_ConcurrentTakeover_HasSingleWinner` — one recovery winner; other caller is `ConcurrentInFlight`.
39. `Checkout_StaleWorkerA_CannotComplete` — fenced update affects zero rows; Worker A writes roll back.
40. `Checkout_StaleWorkerA_CannotFailWorkerBClaim` — failure marker affects zero rows.
41. `Checkout_WorkerB_CompletesSuccessfully` — one Order; request Completed.
42. `Checkout_LeaseGenerationChangedAfterFirstSaveChanges_RollsBackAllWrites` — a test-only command interceptor catches the exact fenced `CheckoutRequests` UPDATE after first SaveChanges, then uses an independent context/connection to atomically change the claim token/lease generation with a compare-and-set predicate (`Id` + old `ClaimToken` + `InProgress`); assert one competing row update, allow the original SQL to continue and assert it affects zero rows. A fresh context must see no Order/OrderItems from Worker A, inventory restored, CartItems intact, and the competing generation preserved. This is a deterministic test interleaving, not a second real checkout worker.
43. `Checkout_RequestCancelledDuringRollback_BoundedTokenStillRollsBack` — reuse the post-SaveChanges claim-generation interleaving from #42; at `TransactionRollingBackAsync`, cancel the HTTP CTS immediately before provider rollback, record that the HTTP token is cancelled while the independent bounded rollback token received by EF/provider remains uncancelled, then verify persisted state and reconciliation using a fresh context.
44. `Checkout_RollbackInterceptorFailure_DisposesAndReconciles` — test-only interceptor throws before provider rollback; asserts disposal/uncertain-outcome handling and fresh-context reconciliation. This is explicitly an interceptor-injected failure, not proof of a real network partition or SQL Server outage.
45. `Checkout_UnknownCommitOutcome_ReconcilesWithoutDuplicates` — existing `PostCommitExceptionInterceptor.TransactionCommittedAsync` simulates the app receiving an exception after the provider has committed; reconciliation returns Replayed and no duplicate Order/reservation is created.
46. `Checkout_FreshDbContext_VerifiesNoDuplicateOrders` — one Order across competing workers.
47. `Checkout_FreshDbContext_VerifiesNoDuplicateInventoryReservations` — reservation incremented once.
48. `Checkout_FreshDbContext_VerifiesNoStaleCartItemDeletion` — stale worker does not delete CartItems.

### 7.4 Per-Migration and Chain Verification — 24 scenarios

**DDL failure vs target precheck distinction:** the SELECT checks in Section 6 are pre-deployment diagnostics and do not automatically stop EF `Up()`. The tests below separately prove that SQL Server rejects a migration's validated FK DDL when invalid existing data is present (expected SQL error 547), and that the failed migration leaves no partially enabled/untrusted FK or incorrectly advanced migration history. Runtime FK tests prove rejection of invalid new writes after a successful migration.

#### M1 — Cart/Product FK (6 scenarios)

49. `Migration_M1_UpgradeFromPreviousMigration_Succeeds`
50. `Migration_M1_WithValidRepresentativeCartItemsAndProducts_Succeeds`
51. `Migration_M1_AddConstraint_WithExistingOrphanCartItems_FailsWithSql547`
52. `Migration_M1_CrossStoreAndMissingProduct_EnforcedByForeignKey`
53. `Migration_M1_ForeignKey_IsEnabledAndTrusted`
54. `Migration_M1_DownAndReUpgrade_Succeeds`

#### M2 — Identity/Session FKs (9 scenarios)

55. `Migration_M2_UpgradeFromPreviousMigration_Succeeds`
56. `Migration_M2_WithPlatformAdminNullableStoreId_Succeeds`
57. `Migration_M2_WithStoreScopedUsersAndSessionTickets_Succeeds`
58. `Migration_M2_AddConstraint_WithOrphanSessionTicketUserId_FailsWithSql547`
59. `Migration_M2_AddConstraint_WithInvalidAspNetUsersStoreId_FailsWithSql547`
60. `Migration_M2_AddConstraint_WithInvalidSessionTicketStoreId_FailsWithSql547`
61. `Migration_M2_UserHardDelete_CascadesToSessionTickets`
62. `Migration_M2_AllThreeForeignKeys_AreEnabledAndTrusted`
63. `Migration_M2_DownAndReUpgrade_Succeeds`

#### M3 — CheckoutRequest/Order FK (8 scenarios)

64. `Migration_M3_UpgradeFromPreviousMigration_Succeeds`
65. `Migration_M3_WithCompletedCheckoutAndSameStoreOrder_Succeeds`
66. `Migration_M3_WithNullOrderIdForInProgressOrFailedCheckout_Succeeds`
67. `Migration_M3_AddConstraint_WithExistingOrphanOrderId_FailsWithSql547`
68. `Migration_M3_AddConstraint_WithCrossStoreOrderIdMismatch_FailsWithSql547`
69. `Migration_M3_ForeignKey_IsEnabledAndTrusted`
70. `Migration_M3_DownAndReUpgrade_Succeeds`
71. `Migration_M3_RuntimeCrossStoreOrderReference_IsRejectedByForeignKey`

#### Combined chain (1 scenario)

72. `Migration_M1_M2_M3_EndToEndChainSmokeTest_Succeeds`

---

## 8. Observability and Safe Audit Events

- **Identity:** session issue/renew/revoke success and failure; rejection reason category; scope type; MFA session re-issuance. Never log raw claims, cookies, tickets, stamps, passwords, MFA secrets, or recovery codes.
- **Checkout:** lease acquisition/takeover, fencing rejection, transaction begin/commit/rollback attempt/result, rollback timeout/failure, commit uncertainty, reconciliation outcome. Include safe correlation/trace IDs and operation identifiers where available.
- **Forbidden:** raw `SessionTicket`, cookie value, `SecurityStamp`, passwords, TOTP/Authenticator secrets, recovery codes, access tokens, or unnecessary PII. Do not add sensitive values to exception messages.
- **Verification:** test/audit assertions must confirm event category and absence of prohibited sensitive values when logging behavior is changed.

---

## 9. Independent Approval Gates

| Gate | Approval scope | What it authorizes | What it does **not** authorize |
|---|---|---|---|
| **Gate T0** | Disposable SQL test isolation | Changes to test fixture/CI configuration required by WP-00 | Production code, production DB, or target deployment changes |
| **Gate A1** | Identity scope architecture | Direction 2 and scoped child-scope validation design | Identity implementation |
| **Gate A2** | Claims/roles/TOCTOU architecture | Reserved role claim type, strict role parity, A2-D1/D2 owner decisions | Identity implementation or any unapproved role schema migration |
| **Gate A3** | Cart/Product FK | Composite FK and index design for M1 | Migration creation or target deployment |
| **Gate A4** | Checkout transaction/fencing | WP-05 transaction order, bounded rollback, reconciliation strategy | Checkout implementation |
| **Gate B** | Identity implementation | WP-01/WP-02 production code and test changes | Schema migration or target deployment |
| **Gate C1** | M1 migration preparation | Create/review/test M1 on disposable SQL Server | Apply M1 to any persistent target |
| **Gate C2** | M2 migration preparation | Create/review/test M2 on disposable SQL Server after M1 in chain | Apply M2 to any persistent target |
| **Gate C3** | M3 migration preparation | Create/review/test M3 on disposable SQL Server after WP-05/WP-06B | Apply M3 to any persistent target |
| **Gate D** | Checkout implementation/testing | WP-05/WP-06B production/test changes | M3 migration creation or target deployment |
| **Gate E** | Target deployment | Apply explicitly named migration(s) to explicitly named target with approved binary/backup/drain/precheck/rollback plan | Any other environment, migration, binary, or deployment window |

Gate E is per target deployment request, not a blanket approval. It must be approved **after** disposable validation and target precheck/compatibility evidence, but **before** executing any target mutation. The migration-creation gates C1–C3 are independent and occur before Gate E.

---

## 10. Risk Register, Rollback, and Open Decisions

| ID | Severity | Risk / evidence | Required treatment |
|---|---|---|---|
| R-00 | **Critical** | Test fixture can fall back to persistent `RetailFlowProduct` and run migrations locally. | WP-00 / Gate T0 before local Phase 7 SQL tests. |
| R-01 | **Critical** | Checkout currently writes `CheckoutRequest.OrderId` before Order persistence and uses request cancellation token for rollback. | WP-05 / Gate A4 + Gate D; TDD and deterministic failure tests. |
| R-02 | **High** | Singleton ticket store does not establish scoped Identity context or revalidate user/security stamp before storing. | WP-01 / Gate A1 + Gate B. |
| R-03 | **High** | Principal/persisted role cardinality and role-claim collision are not fail-closed; no custom role store registration. | WP-02 / Gate A2 + Gate B; settle A2-D1 and A2-D2. |
| R-04 | **Medium** | Session/user StoreId relationships are not physically enforced; ticket StoreId equality with user StoreId remains an application invariant across separate FKs. | WP-03 / Gate C2; WP-01 runtime validation. |
| R-05 | **Medium** | CartItems can carry orphan/cross-store Product references outside CartService. | WP-04 / Gate C1. |
| R-06 | **High** | Existing target rows may violate proposed constraints; local dev DB has no representative rows. | Exact target prechecks and Gate E. |
| R-07 | **Medium** | `StoreAsync` validation and ticket persistence have a TOCTOU window against concurrent membership/security-stamp changes. | Explicit A2-D2 owner decision; do not imply atomicity. |

### Rollback principles

- Revert binaries and schema in a compatibility-safe order; do not mechanically run `Down()` before checking whether the currently deployed binary still depends on the new FK.
- For M3, old CheckoutService instances/workers must be drained before the FK is active; rollback requires draining the WP-05 binary, applying M3 `Down()`, then reverting the binary.
- For every migration, prove `Down()` and re-upgrade on disposable SQL Server before Gate E. If target `Down()` is not safe after real writes, use a separately verified restore/repair plan.
- Capture target backups/restore evidence before Gate E. A backup's existence is not proof of recoverability; restore validation is required by the deployment owner.

### Owner decisions still required

1. Gate T0 — authorize implementation of the disposable SQL test harness.
2. Gate A1 — approve scoped Identity context inside the ticket-store child scope.
3. Gate A2-D1 — DB-level single-role uniqueness vs application enforcement + fail-closed detection.
4. Gate A2-D2 — accept documented TOCTOU residual vs commission a separate stronger serialization design.
5. Gate A2 — approve reserved role-claim type and custom role-store guard.
6. Gate A3 — approve CartItems/Product composite FK.
7. Gate A4 — approve Checkout transaction/rollback sequence.
8. Gates B/C1/C2/C3/D — approve each implementation or migration-preparation scope when its dependencies are met.
9. Gate E — approve each exact target deployment separately; no target is currently approved.

---

## 11. Official References (Version-Aware)

The recommendations below are based on the .NET 10 / EF Core 10 APIs used in the project. Official references are normative for API/provider behavior; they do not replace source-code and SQL Server integration testing.

1. **EF Core — Foreign and Principal Keys / Alternate Keys / Composite FKs**: <https://learn.microsoft.com/en-us/ef/core/modeling/relationships/foreign-and-principal-keys>
   - Supports using primary or alternate principal keys; composite principal/FK property order must match.
2. **EF Core — ExecuteUpdate and ExecuteDelete**: <https://learn.microsoft.com/en-us/ef/core/saving/execute-insert-update-delete>
   - Operations execute immediately, bypass the ChangeTracker, and require explicit transaction boundaries when combined with other writes; rows-affected can implement application concurrency fencing.
3. **EF Core — Transactions**: <https://learn.microsoft.com/en-us/ef/core/saving/transactions>
   - Explicit transaction support; manually controlled transactions are incompatible with implicitly invoked retrying execution strategies unless the complete transaction is executed through the strategy; SaveChanges uses transactions by default.
4. **EF Core — Interceptors**: <https://learn.microsoft.com/en-us/ef/core/logging-events-diagnostics/interceptors>
   - `IDbCommandInterceptor` and `IDbTransactionInterceptor` intercept command execution and transaction events; `AddInterceptors` can be applied to a specifically constructed `DbContextOptions` instance, allowing test-only injection without changing Production DI.
5. **EF Core 10 — `DbTransactionInterceptor` API**: <https://learn.microsoft.com/en-us/dotnet/api/microsoft.entityframeworkcore.diagnostics.dbtransactioninterceptor?view=efcore-10.0>
   - Includes `TransactionRollingBackAsync` before provider rollback and `TransactionRolledBackAsync` after rollback.
6. **ASP.NET Core Identity 10 — `IdentityBuilder.AddRoleStore<TStore>`**: <https://learn.microsoft.com/en-us/dotnet/api/microsoft.aspnetcore.identity.identitybuilder.addrolestore?view=aspnetcore-10.0>
   - Registers an `IRoleStore<TRole>` implementation; runtime DI resolution remains a required test.
7. **ASP.NET Core Identity 10 — `RoleManager.AddClaimAsync`**: <https://learn.microsoft.com/en-us/dotnet/api/microsoft.aspnetcore.identity.rolemanager-1.addclaimasync?view=aspnetcore-10.0>
   - The API used for role claim mutation; the custom role store must be reached through the actual DI registration.
8. **ASP.NET Core Identity EF Core 10 — `RoleStore<TRole,TContext,TKey>`**: <https://learn.microsoft.com/en-us/dotnet/api/microsoft.aspnetcore.identity.entityframeworkcore.rolestore-3?view=aspnetcore-10.0>
   - Confirms the three-generic-parameter EF RoleStore type used by the proposed subclass and exposes role-claim store operations. Exact virtual override signatures/constraints must still compile against the repository's restored package versions.
9. **ASP.NET Core Identity 10 — Identity configuration and Security Stamp validation**: <https://learn.microsoft.com/en-us/aspnet/core/security/authentication/identity-configuration?view=aspnetcore-10.0>
   - Describes security-stamp validation, principal refresh, and the trade-off of validation intervals.
10. **ASP.NET Core Identity 10 — `SecurityStampValidatorOptions.ValidationInterval`**: <https://learn.microsoft.com/en-us/dotnet/api/microsoft.aspnetcore.identity.securitystampvalidatoroptions.validationinterval?view=aspnetcore-10.0>
   - Documents the validation interval option; implementation-specific boundary behavior and current cookie-event branches must still be checked against source.
11. **SQL Server — Disable/Trust Foreign Key Constraints**: <https://learn.microsoft.com/en-us/sql/relational-databases/tables/disable-foreign-key-constraints-with-insert-and-update-statements>
    - Distinguishes enabled constraints from trusted constraints; `WITH CHECK CHECK CONSTRAINT` validates existing data and restores trust.
12. **SQL Server — Create Foreign Key Relationships**: <https://learn.microsoft.com/en-us/sql/relational-databases/tables/create-foreign-key-relationships?view=sql-server-ver17>
    - SQL Server FK constraints may reference primary or unique keys and can be defined over composite columns.
13. **OWASP — Multi-Tenant Security Cheat Sheet**: <https://cheatsheetseries.owasp.org/cheatsheets/Multi_Tenant_Security_Cheat_Sheet.html>
    - Tenant context must be bound to server-verified identity/membership; client-provided tenant selectors are not authorization proof; tenant boundaries must be enforced across access paths.


14. **Microsoft.Data.SqlClient 6.1 — `SqlConnectionStringBuilder`**: <https://learn.microsoft.com/en-us/dotnet/api/microsoft.data.sqlclient.sqlconnectionstringbuilder?view=sqlclient-dotnet-core-6.1>
   - Exposes typed `InitialCatalog` and `DataSource` properties for inspecting the target catalog and SQL Server endpoint; WP-00 must use the builder rather than parse/concatenate connection-string text.
15. **SQL Server — `CREATE DATABASE`**: <https://learn.microsoft.com/en-us/sql/t-sql/statements/create-database-transact-sql?view=sql-server-ver17>
   - Database creation is a DDL operation that must run in autocommit mode; it is separate from the EF migration transaction.
16. **SQL Server — `DROP DATABASE`**: <https://learn.microsoft.com/en-us/sql/t-sql/statements/drop-database-transact-sql?view=sql-server-ver17>
   - A database cannot be dropped while in use; Microsoft documents switching to `SINGLE_USER` and executing the switch/drop in the same batch. `DROP DATABASE` must run in autocommit mode.

---

## 12. Readiness Decision

**Engineering plan review:** `READY FOR OWNER GATE DECISIONS`.

**Implementation state:** `NOT STARTED / NOT APPROVED` by this document. The first executable package is WP-00 and requires Gate T0. After WP-00 passes, proceed one package at a time under its own architecture/implementation/migration gate. No target database deployment is approved.

**Phase 7.1 exit criteria:**

- Owner decisions A1, A2-D1, A2-D2, A3, and A4 are recorded.
- WP-00 is approved and its local/CI test-isolation design is implemented and independently verified before Phase 7 SQL tests run.
- The local coding agent confirms the worktree baseline and all actual file paths/DI/package signatures before RED.
- Every implementation package follows the RetailFlow Engineering Methodology v1.1: source investigation, official version-matched research, PoC/RED, implementation, same-test GREEN, regression/security/concurrency checks, independent review, and evidence-based closure.
- Every migration is serially scaffolded, reviewed, and tested on isolated SQL Server before any separate Gate E target request.

`END OF PHASE 7.1 IMPLEMENTATION READINESS PLAN`
