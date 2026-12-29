---
trigger: model_decision
description: Apply to security-sensitive code, authentication, authorization, tenant isolation, tests, CI, release readiness, observability, or audit evidence.
---
# Security, testing, and evidence
- Threat-model trust boundaries and attacker-controlled inputs.
- Apply least privilege, secure defaults, secret hygiene, safe logging, and explicit authorization checks.
- Do not treat CORS, route obscurity, or client-side filtering as authorization.
- Prefer deterministic tests; use real SQL Server integration tests for SQL-specific behavior and browser tests for browser/session semantics.
- Report test command, environment, result, skipped tests, and limitations. A test not run is not a pass.
- Do not claim production readiness from build/CI success alone; require operational, security, backup/restore, load, monitoring, and deployment evidence appropriate to scope.
- If a credential is found committed, do not reproduce it; assess exposure, recommend rotation if reused, and move configuration to secure CI secrets or short-lived generated credentials.
- Name feature branches `feature/**` (not `feat/**`); `.github/workflows/ci.yml` push triggers only match `main`, `feature/**`, `fix/**`, and `security/**`.
- Because `ci.yml` uses `cancel-in-progress: true`, never report a cancelled CI run as passed, and avoid pushing new commits while verifying an active run unless fixing a confirmed failure.
- For SQL Server `sp_getapplock` concurrency tests, avoid `Task.Delay`; verify waiting sessions via `sys.dm_tran_locks` (`resource_database_id = DB_ID()`, `resource_type = 'APPLICATION'`, `request_status = 'WAIT'`) instead of matching truncated `resource_description`.
- Follow **PoC + TDD (`Red → Green → Refactor`)** for non-trivial code changes, bug fixes, migrations, concurrency, and security work:
  - **PoC:** Validate high-risk architectural, SQL, locking, or security assumptions in an isolated proof/test before modifying Product Host contracts; never equate a PoC with Product Host implementation.
  - **TDD:** Write a failing test first (`RED`), implement the minimal compliant fix (`GREEN`), then refactor cleanly with tests re-run; report both `RED` and `GREEN` evidence in the task summary.
