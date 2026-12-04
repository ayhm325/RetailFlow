# WP-00 — SQL Integration Test Isolation
## Tier 3 Implementation Specification (Gate T0 only)

> [!NOTE] Reconciled Status (2026-12-04)
> This historical WP-00 implementation specification is preserved as a record. `WP-00` and subsequent schema migrations (`21` total through `20261204191035_AddBackendIntegrityAndIndexes`) are implemented on `feature/wp-b-supply-chain` (`1a20b7a6d95e46837a7afdd270742c3213be1dcd`). For current database reality, see [Database-Architecture.md](./Database-Architecture.md) and [EF-Migrations.md](./EF-Migrations.md).

**Project:** RetailFlow
**Repository:** `ayhm325/RetailFlow`
**Local worktree:** `C:\Users\ayhm3\source\RetailFlow`
**Reviewed remote baseline:** `main` @ `17d2882a521b5e6ac439ad9a11ac8bf7e922f956`
**Framework:** .NET 10 / EF Core 10.0.15 / SQL Server
**Authorized scope:** WP-00 test infrastructure and CI test configuration only.
**Execution Status:** Implemented and pushed to `feature/wp00-disposable-sql-test-isolation` (`7fc4ca6b2386154271c23a39d16ef962e4c91cfd`, `252/252` Release tests passing on disposable LocalDB `RetailFlow_WP00_Pass6`); awaiting PR / remote CI verification.
**Canonical engineering reference:** `Phase-7.1-Implementation-Readiness-Reviewed.md` supplied with this task, together with RetailFlow Engineering Methodology v1.1.

---

## 1. Objective and owner authorization

Implement WP-00 so Product Host SQL integration and migration tests can only run against explicitly provisioned, uniquely named, disposable SQL Server databases. Remove every silent fallback from Product Host test fixtures to `RetailFlowProduct` or to general runtime application connection settings.

The owner's instruction to begin implementation authorizes **Gate T0 / WP-00 only**. It does not authorize WP-01/WP-02 Identity production changes, Checkout production changes, EF model changes, migrations M1/M2/M3, persistent Product database changes, or any deployment.

## 2. Baseline and stop conditions

1. Inspect `git status --short --branch`, `git rev-parse HEAD`, and `git rev-parse origin/main` before editing. Do not reset, clean, stash, checkout over, or overwrite existing local modifications.
2. The reviewed remote baseline is `17d2882a521b5e6ac439ad9a11ac8bf7e922f956`. Compare local source to this baseline and report differences that affect WP-00.
3. The owner's previously reported local documentation modifications are outside this task. Preserve them.
4. If `HEAD`, fixture implementation, connection resolver, test projects, CI workflow, or package versions differ materially, record exact paths/lines and stop only the affected portion until reconciled. Do not silently redesign the plan.
5. **Do not run the existing Product Host SQL integration test suite before the unsafe fallback has been removed.** Existing fixture initialization calls `Database.MigrateAsync()` and may target the persistent `RetailFlowProduct` database.
6. The supplied [`Phase-7.1-Implementation-Readiness-Reviewed.md`](./Phase-7.1-Implementation-Readiness-Reviewed.md) is the controlling plan for this task. Do not edit unrelated documentation during WP-00 execution.
7. **SQL host isolation is a hard precondition:** use a dedicated disposable SQL Server instance/container that does not host `RetailFlowProduct`, production data, or unrelated persistent databases. Do not use the existing `Ayhm`/developer SQL Server instance merely because a different database name can be generated. If a dedicated local SQL Server cannot be provisioned, stop the database-dependent portion as `Blocked`; do not fall back to the existing instance.

## 3. Proven source evidence / root cause

At the reviewed baseline, `tests/RetailFlow.Api.IntegrationTests/PublicStoreCatalogIntegrationTests.cs` contains `CatalogSqlTestFixture` with these properties:

- `ResolveConnectionString()` reads `RETAILFLOW_CONNECTION`, then `ConnectionStrings__RetailFlow`, then uses a hard-coded local default `Server=.;Database=RetailFlowProduct;...`.
- `InitializeAsync()` creates a `WebApplicationFactory` and calls `db.Database.MigrateAsync()`.
- `DisposeAsync()` disposes the host but does not drop a database owned by the fixture.
- `DeleteStoresAsync()` deletes rows associated with supplied Store IDs; it is not database isolation and cannot protect migration tests from modifying the shared schema.

At the same baseline, `.github/workflows/ci.yml` provisions an ephemeral SQL Server Docker container and removes it in an `if: always()` cleanup step. Preserve that CI container lifecycle. However, the CI Product migration smoke-test database (`RetailFlowProduct`) must remain separate from per-fixture xUnit databases.

Existing test code already uses `DbTransactionInterceptor` and per-context `DbContextOptionsBuilder.AddInterceptors` in `CheckoutIdempotencyExpirationTests.cs`. That is relevant to later WP-06B only; do not change it in WP-00.

## 4. Research and engineering decisions

Use the Microsoft documentation linked in the reviewed Phase 7.1 document and verify the installed package/API versions. The directly relevant references are:

- [SqlConnectionStringBuilder API](https://learn.microsoft.com/en-us/dotnet/api/microsoft.data.sqlclient.sqlconnectionstringbuilder?view=sqlclient-dotnet-core-6.1) and [SqlClient connection options](https://learn.microsoft.com/en-us/sql/connect/ado-net/connection-options?view=sql-server-ver17) for typed `InitialCatalog`, `DataSource`, `AttachDBFilename`, `UserInstance`, and `FailoverPartner` properties/options.
- [SqlConnectionStringBuilder.AttachDBFilename](https://learn.microsoft.com/en-us/dotnet/api/microsoft.data.sqlclient.sqlconnectionstringbuilder.attachdbfilename?view=sqlclient-dotnet-6.1): a supplied attach-file setting attaches the database and makes it the default database for the connection; reject it rather than trusting `InitialCatalog` alone.
- [SQL Server CREATE DATABASE](https://learn.microsoft.com/en-us/sql/t-sql/statements/create-database-transact-sql?view=sql-server-ver17): creation must run in autocommit mode, not inside explicit or implicit transactions; the page documents creation permissions and recommends restricting them to a small set of logins.
- [SQL Server DROP DATABASE](https://learn.microsoft.com/en-us/sql/t-sql/statements/drop-database-transact-sql?view=sql-server-ver17): drop must run in autocommit mode; Microsoft documents `SINGLE_USER WITH ROLLBACK IMMEDIATE` and running the mode switch/drop in the same batch.
- EF Core interceptors and transaction docs are background references for later WP-06B, not a reason to add production abstractions here.

The implementation decision is:

1. Require both `RETAILFLOW_TEST_SQLSERVER_CONNECTION` and `RETAILFLOW_TEST_SQLSERVER_EXPECTED_DATA_SOURCE`.
2. Parse the supplied connection with `Microsoft.Data.SqlClient.SqlConnectionStringBuilder`.
3. Require `InitialCatalog == "master"` (case-insensitive). Reject any other initial catalog, including `RetailFlowProduct`.
4. Compare `DataSource` with the explicitly configured expected DataSource. Use a documented, conservative comparison (trim plus case-insensitive equality); do not attempt DNS/alias resolution or guess whether a server is “test”. Missing expected DataSource or mismatch must fail before opening a connection or creating a database.
5. Reject connection-string routing/attachment options that can undermine the `master`/DataSource guard: `AttachDBFilename` must be empty, `UserInstance` must be `false`, and `FailoverPartner` must be empty. Use `SqlConnectionStringBuilder` properties; do not parse raw connection-string substrings. Add tests proving each rejected option fails before SQL access. For the administrative `master` connection used by CREATE/DROP, set `Enlist = false` (or otherwise prove it cannot auto-enlist in an ambient `TransactionScope`) so the DDL runs in autocommit mode. Do not rely on a comment that says “no transaction”.
6. Create a unique database name per fixture/run, e.g. `RetailFlowTest_<Guid:N>`, and use a strict identifier allow-list such as `^RetailFlowTest_[0-9a-f]{32}$`. Identifiers cannot be SQL parameters; validate first and quote as a SQL identifier. Never concatenate a caller-provided database name.
7. Create the database from the validated `master` connection in autocommit mode. Mark it as owned by this fixture only after `CREATE DATABASE` succeeds. A collision/error must fail; never adopt an existing database because its name has the expected prefix. Use a test principal with only the permissions required for database creation and cleanup on this dedicated instance; do not grant `sysadmin`/`dbcreator` on any shared or persistent instance. The CI `sa` account (or a local container's equivalent administrative account) is acceptable only while the SQL Server container itself is ephemeral, dedicated to this test run, and destroyed after use.
8. Create the target connection string by changing only `InitialCatalog` on a copy of the validated builder after the disallowed routing/attachment properties have been rejected. Inject that target connection into all Product Host test `DbContext` instances, `WebApplicationFactory` configuration, hosted services, background workers, and helpers for the fixture.
9. On disposal, first dispose hosted services, `WebApplicationFactory`, and all test-owned contexts; clear only the relevant SQL connection pool for the exact target connection; then connect to `master` and drop only the exact database recorded as created by this fixture. Use one autocommit SQL batch for the `SINGLE_USER WITH ROLLBACK IMMEDIATE` and `DROP DATABASE` operations. Never drop a database based on prefix matching alone.
10. If initialization fails after database creation, run the same ownership-checked cleanup path in `finally` while preserving the original initialization exception and reporting any cleanup failure separately. If CREATE may have succeeded remotely but the client cannot prove success/ownership, do not guess or delete by prefix; report a possible orphan database for manual review.
11. Keep migration tests isolated from each other. Every scenario that requires a predecessor migration state must create its own database (or an independently owned database fixture that is never shared across concurrent scenarios), migrate it to the exact predecessor ID, perform the scenario, and dispose it. Never reuse a database left in a partially failed migration state.

## 5. Scope — allowed files and forbidden changes

### Allowed scope

- `tests/RetailFlow.Api.IntegrationTests/**` — SQL fixture/database lifecycle, migration-test helper/fixtures, and focused harness tests.
- `.github/workflows/ci.yml` — supply the dedicated test `master` connection and expected DataSource to Product Host integration tests, while preserving the existing ephemeral SQL Server container and Product migration smoke test.
- A narrowly required test-only configuration/helper file under the integration test project if the local project structure makes that cleaner.

Perform a repository-wide search of Product Host test projects for connection fallbacks, `UseSqlServer`, `Database.Migrate/MigrateAsync`, `IMigrator`, `WebApplicationFactory`, and database create/drop helpers. Inventory all matches before deciding the exact changed files. Do not modify IdentitySpike or SessionTransportSpike test infrastructure unless a concrete Product Host test-isolation dependency is discovered; report separate Spike paths rather than expanding scope automatically.

### Explicitly forbidden

- No changes under `src/**` or production runtime code.
- No `RetailFlowDbContext` model/configuration changes.
- No EF migration or model snapshot generation/editing.
- No schema/data changes in the developer `RetailFlowProduct` database or any persistent/non-test database.
- No test connection fallback to `RETAILFLOW_CONNECTION`, `ConnectionStrings__RetailFlow`, appsettings, or a hard-coded Product database.
- No alteration to the existing CI ephemeral SQL Server create/cleanup lifecycle except wiring the new test-only settings and separating the xUnit fixture DB from the Product migration smoke DB.
- No new packages unless an actual missing API is demonstrated and the package choice is separately justified.
- No commit, push, PR, merge, deployment, or target database mutation.

## 6. Required implementation sequence (TDD)

### Step 1 — Inventory before touching code

Search and record:

- Every Product Host SQL integration test fixture and connection resolver.
- Every direct `UseSqlServer`, `Database.MigrateAsync`, `IMigrator`, `EnsureCreated`, raw `CREATE/DROP DATABASE`, `WebApplicationFactory`, and background service startup in Product Host tests.
- All configuration aliases used by `ConnectionStringResolver` and the Product Host test startup.
- The exact CI environment variables and order in which migration smoke and test jobs run.

Deliver a table: path, current connection source, database lifecycle, whether it can hit Product DB, intended new isolation behavior.

### Step 2 — RED: configuration and ownership safeguards

Add focused tests that prove:

- Missing `RETAILFLOW_TEST_SQLSERVER_CONNECTION` fails fast without attempting SQL connection.
- Missing `RETAILFLOW_TEST_SQLSERVER_EXPECTED_DATA_SOURCE` fails fast.
- A DataSource mismatch fails before any SQL command runs.
- Any supplied connection whose `InitialCatalog` is not `master` is rejected, including `RetailFlowProduct`.
- Non-empty `AttachDBFilename`, `UserInstance=true`, or non-empty `FailoverPartner` is rejected before SQL execution.
- The administrative connection cannot auto-enlist in an ambient transaction; CREATE/DROP execute in autocommit mode.
- Invalid/generated database identifiers are rejected before SQL execution.
- A fixture that did not successfully create a database cannot drop it; a name prefix alone never grants ownership.

Run only these non-database/configuration tests first. Confirm RED is caused by the missing isolation behavior, not a broken fixture or test setup. Record exact test names and output.

### Step 3 — Implement disposable database ownership

Implement a small internal test-only helper responsible for:

- Validating the master connection and expected DataSource.
- Generating and validating a fixture-owned database name.
- Creating the DB from `master` using autocommit SQL.
- Returning the exact fixture target connection string.
- Tracking the created DB name as an ownership token/state only after successful creation.
- Disposing contexts/host, clearing the exact connection pool, and dropping only the owned DB.
- Cleaning up correctly when fixture initialization fails midway.

Avoid global mutable static connection strings. Ensure parallel fixture instances have unique DB names and independent ownership state.

### Step 4 — Wire every Product Host fixture/host to the owned database

- Remove `DefaultLocalConnectionString` and all general-runtime fallback reads from `CatalogSqlTestFixture`.
- Update fixture initialization so it creates its database from `master`, then supplies the target database connection to both `RETAILFLOW_CONNECTION` and `ConnectionStrings:RetailFlow` in the `WebApplicationFactory` in-memory configuration (or the exact configuration keys the local connection resolver actually consumes).
- Ensure the fixture's own `CreateDbContext()` and all other helpers use the same target connection.
- Verify `WebApplicationFactory`-created hosted services, health checks, background maintenance services, and any DI-resolved DbContext use the fixture DB too.
- `SELECT DB_NAME()` must return the owned DB from both a direct fixture DbContext and a DbContext resolved through the test host.
- Keep disposal ordering safe: stop host/background services and dispose contexts before dropping the DB.

### Step 5 — Isolate migration scenarios

For each existing migration-specific test:

- Determine the exact migration predecessor and exact purpose of the scenario.
- Ensure each independent success/failure/Down/re-upgrade case starts from an independently owned database at that predecessor state.
- Failed migration tests must verify actual SQL Server DDL behavior, migration history state, and absence of partial/untrusted constraints using a fresh connection/context.
- Do not let migration scenarios mutate the shared Product test DB or another scenario's DB.
- Do not scaffold M1/M2/M3 in WP-00; those remain separately gated future packages.

### Step 6 — Wire CI safely

Preserve the existing ephemeral Docker SQL Server container. In its startup step, additionally export:

- `RETAILFLOW_TEST_SQLSERVER_CONNECTION=Server=localhost,1433;Database=master;...` using the same ephemeral SQL credentials and TLS settings as the current container connection.
- `RETAILFLOW_TEST_SQLSERVER_EXPECTED_DATA_SOURCE=localhost,1433` (or the exact `DataSource` value returned by the builder for the chosen connection string).

Keep `RETAILFLOW_CONNECTION` / `ConnectionStrings__RetailFlow` for the explicit Product migration smoke-test database if the workflow still needs them. Product Host test fixtures must use only the dedicated WP-00 variables to create their own DBs and must override the runtime connection inside their own `WebApplicationFactory`. Keep the existing `if: always()` Docker cleanup.

Never echo unmasked credentials or connection strings into workflow logs. Mask any newly constructed secret connection string.

### Step 7 — GREEN and regression

After implementation:

1. Re-run the focused WP-00 RED tests and prove the same tests are now GREEN.
2. Run harness checks for missing/mismatched settings, non-master catalogs, unique parallel fixture DBs, `SELECT DB_NAME()` through every path, ownership-only cleanup, and failed-initialization cleanup.
3. Run the Product Host API integration suite only after all fixtures are proven to use disposable databases.
4. Run migration test subsets only against their owned predecessor-state DBs.
5. Run `dotnet build RetailFlow.slnx --configuration Release` and the relevant `dotnet test` project/solution commands using the local/global SDK pinned by `global.json`.
6. Validate CI workflow syntax and run the GitHub Actions workflow after push/PR only if separately approved. Do not push as part of this task.
7. Check `git diff --check`, whitespace, status, and verify no files outside allowed scope changed.

Do not use `Thread.Sleep` to establish test ordering. Use deterministic synchronization. Do not claim all 72 Phase 7 acceptance scenarios have passed merely because WP-00 harness checks pass.

## 7. Acceptance criteria for WP-00

WP-00 is complete only when all of the following are evidenced:

- Both dedicated test environment settings are mandatory and validated before SQL access.
- Provisioning runs only against a dedicated disposable SQL Server instance/container, not the existing developer instance containing `RetailFlowProduct` or any production/shared instance.
- `DataSource` is checked against the exact configured allow-list value; `InitialCatalog` must be `master` for the provisioning connection.
- `AttachDBFilename` and `FailoverPartner` are empty, `UserInstance` is false, and the administrative connection does not auto-enlist in an ambient transaction.
- No Product Host SQL test can fall back to `RetailFlowProduct` or general application connection settings.
- Each fixture owns a unique disposable DB, and parallel fixtures do not share it.
- Every fixture/test-host/worker DbContext uses the fixture-owned database (`SELECT DB_NAME()` evidence).
- Cleanup drops only the exact database successfully created by that fixture, and does not drop unrelated databases.
- Partial initialization is cleaned up without adopting/deleting a database the fixture did not create.
- Migration scenarios use isolated databases at exact predecessor states.
- CI's ephemeral SQL Server lifecycle remains intact; Product migration smoke and xUnit fixture databases are distinct.
- Relevant build and test results are recorded against the local commit SHA.
- No Production source, EF model/configuration, migration, persistent DB, user data, or deployment was changed.

## 8. Required final report

Return an implementation closure report with:

1. Task Tier and exact scope.
2. Local branch, `HEAD`, remote baseline, and pre/post `git status`.
3. Source inventory and files changed.
4. Root cause and exact fix.
5. Microsoft documentation URLs consulted and which implementation choices they support.
6. RED test names/output and why the failure represented the intended missing behavior.
7. GREEN, regression, build, migration-isolation, and harness test commands plus exact pass/fail counts.
8. Evidence for `SELECT DB_NAME()` and DataSource checks.
9. Evidence of database creation and cleanup ownership without exposing credentials.
10. CI YAML changes and workflow validation status.
11. Explicit declaration that no Production source, EF migrations, persistent database, commit, push, PR, merge, or deployment was changed/performed.
12. Remaining risks, limitations, and any stop condition encountered.

**Do not mark WP-00 `Verified` if any harness check or disposable database lifecycle assertion remains unrun.** If local SQL Server permissions are unavailable, complete only safe non-DB preparation, report `Blocked` for the DB-dependent portion, and do not use `RetailFlowProduct` as a workaround.
