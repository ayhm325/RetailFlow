# SEC-BACKUP-01 — Backup Metadata, File Boundary & Retention Hardening

**Work Package:** `SEC-BACKUP-01`  
**Task Tier:** `Tier 3 — Critical`  
**Status:** **Code remediation implemented and CI-verified; production recovery/security gates remain open.**  
**Verified code commit:** `7e924efedd7be00bf3ea6565fc6ee64828a99abf`  
**Repository baseline:** `main` @ `99a4c1344fa677273d40edb8790da53b192f6522` (included in the feature-branch merge)  
**Working branch:** `feature/security-backup-integrity-phase1`  
**Verification date:** 2026-12-20

> This record documents one bounded code-remediation work package. It is not a production restore certificate, an external penetration-test report, an ASVS attestation, or a Production Security Sign-Off.

## 1. Scope and non-scope

**In scope**

- SQL backup operational scripts and their persisted Manifest / schedule-state metadata.
- Manifest-controlled paths used by off-site retry and retention.
- Backup / retention concurrency and script executable modes.
- Safe handling of the `sqlcmd` password.
- Regression coverage and a required CI release-gate job.

**Out of scope**

- Production SQL Server provisioning, server TLS certificate installation, CA trust distribution, TDE, and SQL Audit.
- Creating/exporting the SQL backup encryption certificate and protecting its private key.
- Selecting backup retention periods or RPO/RTO.
- Provisioning or validating a real off-site object-storage destination, immutability/Object Lock, or production credentials.
- Running a production restore drill or changing production data.
- Full OWASP ASVS 5.0.0 row-by-row reassessment, DAST, or external penetration testing.

No production database, production secret, live off-site destination, or deployment was used by this work package.

## 2. Baseline and evidence provenance

The branch was synchronized with the latest `main` by a merge commit on the feature branch only. The tested code tree is identified by the verified code commit above. RetailFlow CI #815 ran on the synchronized feature-branch head and completed successfully.

| Evidence | Result |
|---|---|
| RetailFlow CI | [Run #815](https://github.com/ayhm325/RetailFlow/actions/runs/50602625905) — **completed / success** |
| Security & Supply Chain | [Run #261](https://github.com/ayhm325/RetailFlow/actions/runs/50602625648) — **completed / success** for configured jobs |
| Backup Operations gate | **30 assertions passed, 0 failed**; Bash syntax checks passed |
| SQL Integration | Shards: **248 + 247 + 247 = 742 passed** |
| Playwright + Axe-Core | Shards: **44 + 44 + 43 = 131 passed** |
| Product Host Build / Unit / Spike | All jobs completed successfully |
| Redis Integration | Completed successfully |
| Frontend Quality Gates | Completed successfully |
| Windows PowerShell 5.1 publish compatibility | Completed successfully |
| Product Host publish artifact | Assembled, verified over HTTP against isolated SQL Server, and uploaded successfully |

Security & Supply Chain also ran Gitleaks, .NET/Web SBOM generation, and npm audit successfully. Dependency Review and the PR-only Security Gate were **Skipped** because the run was triggered by a push, not a pull request; they are not counted as successful checks.

## 3. Confirmed root causes and PoC boundary

### 3.1 Manifest and schedule-state files were treated as executable shell

Before remediation, `backup-sql.sh`, `retention-sql.sh`, and `backup-scheduler.sh` used Bash `source` on data files containing Manifest or scheduler state. GNU Bash defines `source` as reading and executing commands from the named file in the current shell context.

An isolated PoC used a synthetic data-only Manifest whose value contained a shell command. Reading that file with `source` executed the command and created a marker file.

**Exploitability boundary:** the PoC proves that the file contents are executable when the file is sourced. It does not prove a remote attacker can write the Manifest. Write access to the shared backup volume is a separate prerequisite and remains part of the residual trust-boundary assessment.

### 3.2 Manifest-controlled paths crossed the backup directory boundary

Retention previously passed the Manifest's `file_path` directly to `rm`. Off-site retry also trusted the path for checksum and upload. A malformed or modified Manifest could therefore influence which file was read, uploaded, or deleted.

### 3.3 Other verified operational weaknesses

- `sqlcmd` received its password through `-P`, which Microsoft documents as an insecure command-line option.
- Retention did not acquire the same atomic lock used by backup and off-site retry operations.
- The scheduler invoked backup scripts directly, while the Git modes of those scripts were non-executable (`100644`), producing exit code `126` in CI.
- Invalid Manifest state was not consistently treated as an untrusted repository state before starting new backup work.

## 4. Implemented changes

| File | Change |
|---|---|
| `scripts/ops/backup-state-lib.sh` | New allowlisted, bounded data parser for Manifest and scheduler state; rejects symlinks, duplicate/unknown keys, malformed lines, oversized records, and non-canonical numeric values. |
| `scripts/ops/backup-state-lib.sh` | Adds canonical real-path validation constrained to the expected `full/`, `diff/`, or `log/` directory and file extension. |
| `scripts/ops/backup-sql.sh` | Removes `source` of Manifest and schedule-state files; loads only the fixed trusted helper. |
| `scripts/ops/backup-sql.sh` | Validates path and SHA-256 before off-site checksum/upload; uses the validated canonical path. |
| `scripts/ops/backup-sql.sh` | Replaces `sqlcmd -P` with `SQLCMDPASSWORD` for the three SQLCMD invocations. |
| `scripts/ops/backup-sql.sh` | Treats invalid Manifest metadata as fail-closed for new `FULL` / `DIFF` backups before issuing SQL backup commands. `LOG` is deliberately not blocked by this gate so an existing transaction-log backup chain can continue. |
| `scripts/ops/backup-sql.sh` | Emits `retailflow_backup_manifest_validation_status` so monitoring can distinguish valid and invalid Manifest state. |
| `scripts/ops/retention-sql.sh` | Parses metadata as data, rejects symlinked manifests, validates every Manifest and path before the first deletion, and aborts the entire sweep if any record fails preflight. |
| `scripts/ops/retention-sql.sh` | Acquires the same `backup.lock` as backup / retry; exits with code `4` when another operation owns the lock and never removes a lock it did not acquire. |
| `scripts/ops/backup-scheduler.sh` | Parses schedule state through the trusted helper; malformed state does not execute shell statements and causes safe scheduling recovery. |
| Script file modes | Restores `100755` for the scripts invoked as executables. |
| `scripts/tests/test-backup-ops.sh` | Adds regression checks for code execution, symlinks, path traversal, fail-closed backup creation, all-or-nothing retention preflight, lock contention, decimal parsing, and password command-line exposure. |
| `.github/workflows/ci.yml` | Adds `backup-ops-tests` (syntax + regression suite) and makes it a required dependency of the aggregate Release Gate. The latest-main CI changes for MFA/E2E were preserved. |

### 4.1 Fail-closed and availability trade-off

Invalid Manifest metadata blocks new `FULL` / `DIFF` operations because those operations depend on a trustworthy view of pending off-site backups and retention state. The `LOG` mode is allowed to continue to avoid interrupting the SQL transaction-log chain. The invalid metadata state is emitted as a metric and must be investigated; allowing LOG is not a claim that the metadata has become trustworthy.

### 4.2 TDD and process evidence

The executable-file PoC was reproduced in an isolated harness before the production-script change. Regression tests were then added to prove the repaired behavior. The test suite was not committed in a deliberately failing state before the implementation change; this is recorded as a TDD evidence deviation rather than claiming an automated RED commit that does not exist.

## 5. Verification details

The required CI job runs:

```bash
bash -n scripts/ops/backup-state-lib.sh
bash -n scripts/ops/backup-sql.sh
bash -n scripts/ops/retention-sql.sh
bash -n scripts/ops/backup-scheduler.sh
bash -n scripts/tests/test-backup-ops.sh
bash scripts/tests/test-backup-ops.sh
```

The latest verified result is **30 passed / 0 failed**. The full CI result is tied to code commit `7e924efedd7be00bf3ea6565fc6ee64828a99abf`; it must not be generalized to a later source change without rerunning the required checks.

## 6. Rollback and compatibility

- No EF migration, schema change, product API change, Identity change, or storefront contract change was introduced.
- Rollback is a reviewed revert of the Phase 1 feature-branch commits; do not reset or rewrite shared branch history.
- Keep the Manifest and scheduler-state formats as key/value data. The parser is deliberately allowlisted; adding a new field requires a corresponding parser and regression-test update.
- Do not revert executable file modes while the scheduler continues to invoke scripts directly.
- Do not deploy this branch solely because CI passed; production provisioning and restore gates remain open.

## 7. Residual risks and open decisions

1. **Shared backup volume trust boundary:** `deploy/docker-compose.prod.yml` mounts the same `sql-backups` volume into both SQL Server and the backup sidecar. The parser prevents shell execution and constrains paths, but it does not cryptographically authenticate metadata against a compromised writer with access to that volume. A separate protected metadata store, stricter volume permissions/isolation, signed manifests, and immutable off-site storage require a separate design decision.
2. **Backup encryption certificate:** `REQUIRE_BACKUP_ENCRYPTION=true` and `BACKUP_CERT_NAME` are configured, but `deploy/sql/init-least-privilege.sql` does not yet provision the Database Master Key, backup certificate/private-key recovery process, and complete least-privilege certificate metadata access. Production encrypted backups remain blocked until provisioned and tested.
3. **SQL Server TLS:** Production connection strings require certificate validation, but the Compose template does not yet demonstrate complete SQL Server 2022 Linux server-certificate configuration and CA trust for the API and backup sidecar. Do not weaken verification with `TrustServerCertificate=True`.
4. **Retention policy mismatch:** `BACKUP_LOG_RETENTION_DAYS=7` is present in deployment configuration, while the current retention script consumes `BACKUP_RETENTION_DAYS`. The seven-day LOG retention value is therefore not independently applied. Do not change retention windows until the Product Owner approves RPO/RTO and the recovery-chain policy.
5. **Backup operator privilege:** the backup identity has `CREATE DATABASE` in `master` to support required restore metadata/verification operations. This documented SQL Server permission trade-off needs DBA/owner review and compensating controls; it was not silently removed.
6. **Live recovery evidence:** CI integration tests and the publish artifact test do not replace a production-representative off-site upload, isolated restore drill, key/certificate recovery drill, and measured RPO/RTO.
7. **Security assurance:** no external penetration test, DAST, or full ASVS 5.0.0 Level 2 row-by-row re-audit was performed by this work package. Repository Branch Protection / Required Checks were not verifiable through the available GitHub API permissions.

## 8. Official references

| Topic | Official source |
|---|---|
| Bash `source` semantics | [GNU Bash Manual — Bourne Shell Builtins](https://www.gnu.org/software/bash/manual/html_node/Bourne-Shell-Builtins.html) |
| `sqlcmd -P` security and `SQLCMDPASSWORD` | [Microsoft Learn — sqlcmd utility](https://learn.microsoft.com/en-us/sql/tools/sqlcmd/sqlcmd-utility?view=sql-server-ver16) |
| Backup encryption certificate / private-key recovery | [Microsoft Learn — Backup Encryption](https://learn.microsoft.com/en-us/sql/relational-databases/backup-restore/backup-encryption?view=sql-server-ver16) |
| Restore verification permissions | [Microsoft Learn — RESTORE VERIFYONLY](https://learn.microsoft.com/en-us/sql/t-sql/statements/restore-statements-verifyonly-transact-sql?view=sql-server-ver16) |
| SQL Server 2022 Linux TLS | [Microsoft Learn — Encrypt connections to SQL Server on Linux](https://learn.microsoft.com/en-us/sql/linux/sql-server-linux-encrypted-connections?view=sql-server-ver16) |

**Decision:** Phase 1 code remediation is ready for human review on the feature branch. It does not authorize merge to `main`, deployment, or Production Security Sign-Off.
