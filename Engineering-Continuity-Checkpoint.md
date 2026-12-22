# RetailFlow — Engineering Continuity Checkpoint

**Document:** `Engineering-Continuity-Checkpoint.md` *(Project Root)*  
**Project:** `ayhm325/RetailFlow`  
**Updated:** `2026-12-22`  
**Purpose:** Single source of truth for engineering context, verified baseline, decisions, evidence, blockers, and execution order across AI/human sessions.

> **Important Note on File Location:** This checkpoint is stored at the repository root (`Engineering-Continuity-Checkpoint.md`) as requested, rather than `doc/00-governance/Engineering-Continuity-Checkpoint.md`. Move it into `doc/00-governance/` later only if the owner wants it indexed under the documentation tree.

---

## 1. Project Objective

Prepare RetailFlow for its first approved Multi-Vertical Commerce database migration without risking existing data, tenant isolation, operational availability, or recoverability.

The immediate objective is to close **M0 (Database and Backup Readiness)** before authorizing **M1**.

**No target-model migration is authorized while M0 remains `HOLD`.**

---

## 2. Baseline and Repository State

| Field | Verified Value |
|---|---|
| **Current Verified `main` HEAD SHA** | `a69aabd3a4354bbf321109aea13b1d9a2b0bc152` *(Merge PR `#110`)* |
| **Previous Historically Assessed SHA** | `ce338fb0049fae4b23415cc2e7b98248319735b8` *(superseded by PR `#110`)* |
| **Working Tree State at Checkpoint Creation** | Clean before adding this file (untracked until committed on a feature branch) |
| **PR `#110` Status** | **Merged into `main`** (`docs/reference-architecture-target-erd` — docs sync + proposed target architecture) |
| **`ADR-018` Approval Status** | **`Proposed — product direction approved; technical model requires review`** *(merging PR `#110` did NOT approve implementation or M1)* |

**At the beginning of every new work session:**
1. Inspect `git status`, current branch, and `HEAD`.
2. Fetch remote references when network access is available.
3. Verify actual `origin/main`.
4. Inspect open Pull Requests and relevant feature branches.
5. Compare any staged/local artifacts with tracked repository files.
6. Record the new baseline before modifying anything.

Never assume the repository is unchanged from the previous session.

---

## 3. Current Workstream Status

| Workstream | Status | Closure Evidence Required |
|---|---|---|
| **M0.1 Physical Database Audit** | **HOLD** | Live read-only schema, `__EFMigrationsHistory`, and data-quality evidence |
| **M0.2 Restore Tool Hardening** | **PARTIAL** | Correctness, security, and SQL Server integration tests |
| **M0.2.1 Security Review** | **PARTIAL** | Independent security checks and SQL integration |
| **M0.2.2 Correctness Review** | **PARTIAL** | Fix remaining findings and verify against SQL Server |
| **M0.2.3 Final Restore Hardening** | **NOT STARTED** | Corrected code, verified shell patch, real integration harness, tests, and review |
| **M0.3 Disposable SQL Integration** | **NOT EXECUTED** | Real disposable SQL Server FULL/DIFF/LOG/encrypted backup & restore tests |
| **M0.4 Physical Database Audit** | **NOT EXECUTED** | Authorized read-only physical database inspection |
| **M0.5 Real Backup Restore Drill** | **NOT EXECUTED** | Actual backup restore and explicit zero-error `DBCC CHECKDB` |
| **M0.6 Governance Sign-off** | **NOT APPROVED** | Owner-approved RPO/RTO, recovery controls, and technical approval of `ADR-018`/Target ERD |
| **M1 Target-Model Migration** | **BLOCKED** | Formal M0 `GO` and approved target model |

---

## 4. Verified M0.2.2 Findings Still Open (Input to M0.2.3)

All findings below were verified against the staged M0.2.2 artifacts (not yet committed to the repository):

1. **Encryption detection (`KeyAlgorithm = NO_ENCRYPTION`):** Unencrypted backups may be misclassified if SQL Server returns `NO_ENCRYPTION` (or non-empty sentinel text) instead of `NULL`/empty string.
2. **Volume-specific free space check:** The staged M0.2.2 script queried `sys.dm_os_volume_stats(DB_ID('master'), 1)` rather than verifying available space on the **actual destination volume** for each restore target directory.
3. **Placeholder integration harness:** `Test-SqlRestoreDrillIntegration.ps1` only prints scenario descriptions and exits `2`; it is **not** a real SQL Server integration test harness.
4. **Target-policy trust anchor:** `-ExpectedPolicySha256` and `-TargetPolicyPath` are both caller-supplied; an independent owner-controlled trust anchor is required.
5. **Policy field validation:** `allowedPurpose` inside the matched `approvedTargets` entry is not yet validated against the drill purpose.
6. **Migration baseline provenance:** `-ExpectedMigrationIds` and `-ExpectedBaselineSha` are not yet cryptographically/procedurally derived directly from the declared Git commit SHA.
7. **Corrupt shell patch:** `backup-sql-m021-remediation.patch` failed `git apply --check` (`exit 128` — corrupt hunk header) and must be regenerated cleanly against `scripts/ops/backup-sql.sh` on a writable feature branch (`M0-R16`, `M0-R17`, `M0-R18`).
8. **Evidence separation:** Unit/static tests must never be represented as evidence of SQL Server integration or an actual database restore.

---

## 5. Existing Evidence Summary (Historical — Re-run If Files Change)

- **Repository EF Core Baseline (`main` @ `ce338fb`, re-verify on `a69aabd` if code changed):** `41` `DbSet<T>` (`39 public`, `2 internal`), `29` Fluent API configs, `48` tables in snapshot, `49` migrations, `48` `.Designer.cs` (`20261209200000_AddElectronicsCatalogTemplate.cs` lacks `.Designer.cs`), `0` pending model changes.
- **M0.2.2 PowerShell unit/static test result (staged artifact):** `Passed=35, Failed=0` on Windows PowerShell `5.1.29683.1000` (`1` `SKIP` — `Microsoft.Data.SqlClient` `net462` side-by-side runtime dependency assemblies missing in PS 5.1).
- **Backup shell patch (`git apply --check`):** **FAIL (`exit 128`)**.
- **`PSScriptAnalyzer`:** **NOT EXECUTED** *(not installed)*.
- **`shellcheck`:** **NOT EXECUTED** *(not installed)*.
- **Disposable SQL Server integration:** **NOT EXECUTED**.
- **Real operational restore drill:** **NOT EXECUTED** (`RECOVERABILITY NOT PROVEN`).
- **`DBCC CHECKDB` against a real restored DB:** **NOT EXECUTED**.
- **RPO / RTO:** **NOT DEFINED**.

---

## 6. Critical Repository vs. Staged Artifact Paths

### Already Tracked in Repository (`main` @ `a69aabd3a4354bbf321109aea13b1d9a2b0bc152`)
- `scripts/ops/Invoke-SqlRestoreDrill.ps1` *(original unhardened script on `main`)*
- `scripts/ops/backup-sql.sh`
- `scripts/ops/retention-sql.sh`
- `scripts/ops/backup-scheduler.sh`
- `scripts/ops/backup-state-lib.sh`
- `doc/00-governance/Documentation-Inventory-and-Synchronization.md` *(added by PR `#110`)*
- `doc/00-governance/Repository-Baseline.md`
- `doc/02-architecture/adr/ADR-018-Multi-Vertical-Commerce-Core-and-Catalog.md` *(status: `Proposed`)*
- `doc/05-data/Target-Data-Model-and-ERD.md` *(status: `Proposed`)*
- `doc/05-data/Commerce-Data-Model-Review-and-Decision-Register.md` *(status: `Proposed`)*
- `doc/05-data/Database-Architecture.md` *(synced by PR `#110`)*
- `doc/05-data/EF-Migrations.md` *(synced by PR `#110`)*
- `doc/10-open-items/Production-Gaps-and-Decision-Backlog.md`

### Staged Artifacts NOT Yet Committed to Repository
These files exist only outside Git until reviewed and integrated onto a feature branch:
- Hardened `scripts/ops/Invoke-SqlRestoreDrill.ps1` (M0.2.2 draft)
- `scripts/ops/Test-InvokeSqlRestoreDrill.ps1`
- `scripts/ops/Test-SqlRestoreDrillIntegration.ps1` *(placeholder — replace in M0.2.3)*
- `scripts/ops/restore-target-policy.example.json`
- `backup-sql-m021-remediation.patch` *(needs clean regeneration)*
- `doc/08-operations/Backup-and-Restore-Runbook.md`
- `doc/05-data/M0-Database-and-Backup-Readiness-Assessment.md`
- `doc/05-data/M0-Database-Inventory.md`
- `doc/05-data/M0-Data-Quality-and-Migration-Readiness.md`
- `doc/05-data/M0-Backup-Restore-Evidence.md`
- `doc/00-governance/M0-Risk-Register.md`
- `doc/00-governance/M0.2.2-Independent-Code-Review.md`

---

## 7. Execution Order

1. **Step A — Repository Reconciliation:** Verify current `origin/main` (`a69aabd...` or newer), compare staged M0.2.2 artifacts against tracked files, and create a dedicated feature branch.
2. **Step B — M0.2.3 Final Restore Hardening:** Fix all 8 findings in Section 4 (no endless rewrites).
3. **Step C — M0.3 Disposable SQL Server Integration:** Build and run real disposable SQL Server backup/restore tests (`FULL`, `DIFF`, `LOG`, multi-set, encrypted, `DBCC CHECKDB`).
4. **Step D — M0.4 Physical Database Audit (`M0.1`):** Use authorized read-only access to inspect actual schema, `__EFMigrationsHistory`, FKs, indexes, triggers, row counts, sizes, and data quality.
5. **Step E — M0.5 Real Backup Restore Drill:** Restore an authorized real backup copy to an isolated non-production target and capture explicit zero-error `DBCC CHECKDB` output + RTO evidence.
6. **Step F — M0.6 Governance & Recovery Sign-off:** Owner approves RPO/RTO, retention, encryption/DMK recovery, Data Protection recovery, off-site immutability, and technical design (`ADR-018` + Target ERD).
7. **Step G — M0 Final Gate (`GO` / `HOLD` / `NO-GO`):** Do **not** start M1 until `GO` is formally supported and approved.

---

## 8. M0 `GO` Acceptance Criteria

M0 cannot be marked `GO` unless all applicable items are directly evidenced:
1. Actual target database schema inspected.
2. `__EFMigrationsHistory` reconciled against exact source baseline SHA.
3. Data integrity checks completed (orphans, duplicates, store ownership, inventory consistency).
4. Actual backup chain identified and verified.
5. Real backup restored in an isolated non-production environment.
6. `DBCC CHECKDB` explicitly proves zero allocation and zero consistency errors.
7. RPO and RTO formally approved by the owner.
8. Backup encryption certificate and DMK recovery proven.
9. ASP.NET Core Data Protection certificate recovery tested.
10. Independent/off-site immutable backup protection evidenced.
11. Durable external dependencies included in recovery planning.
12. `ADR-018` and Target ERD formally reviewed and approved.
13. Blocking M0 risks closed with direct evidence.
14. Runbooks, logs, and recovery evidence preserved in Git / audit storage.

---

## 9. Mandatory Engineering Rules

- Never modify `main` directly or overwrite user changes.
- Never execute DDL/DML during M0.1/M0.4 read-only assessment.
- Never execute `dotnet ef database update` or `Update-Database` during M0.
- Never restore over an existing database or restore to Production during a drill.
- Never use `WITH REPLACE` or `DBCC CHECKDB ... REPAIR_ALLOW_DATA_LOSS`.
- Never expose credentials, customer data, certificates, private keys, or production secrets.
- Never report `NOT EXECUTED` as `PASS`, or claim an uncommitted artifact is tracked in Git.
- Never embed local `file:///C:/...` links in repository documentation.
- Base technical rules on official Microsoft / SQL Server documentation.
- Distinguish source-code evidence from live operational evidence.

---

## 10. Session Completion Protocol

At the end of every work session:
1. Record exact source SHA and feature branch SHA.
2. Record files changed.
3. Record exact commands executed and real outputs.
4. Record test counts and skipped/unexecuted checks.
5. Record live SQL Server access and restore status.
6. Update the M0 Risk Register and this checkpoint.
7. State the **exact next authorized task**.
8. Confirm M1 and target-model migrations remain blocked unless formally approved.

---

## Immediate Next Authorized Task

**`M0.2.3 — Final Restore Implementation Hardening`** (on a dedicated feature branch based on verified `main`).

Do **not** start M1, create target-model migrations, modify any database, or merge to `main`.
