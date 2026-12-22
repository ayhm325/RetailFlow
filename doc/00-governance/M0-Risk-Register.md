# M0 — Risk Register (M0.2.3 Updated)

**Verified `main` SHA:** `a69aabd3a4354bbf321109aea13b1d9a2b0bc152`  
**Feature Branch:** `feature/m0-2-3-final-restore-hardening`  
**Overall M0 Gate:** **HOLD**

| ID | Risk | Severity | M0.2.3 Status | Evidence / Next Action | Blocking M1? |
|---|---|---|---|---|---|
| `M0-R01` | Encryption metadata misclassification (`NO_ENCRYPTION`) | High | **Fixed in Code (`30/30` unit/static)** | `Get-BackupEncryptionState` tested for blank, `NO_ENCRYPTION`, `AES_256`, and unknown metadata; SQL integration pending (`M0.3`) | **Yes** *(until M0.3/M0.5)* |
| `M0-R02` | Unrelated volume capacity check (`DB_ID('master'), 1`) | High | **Fixed in Code (`30/30` unit/static)** | Cross-applies `sys.master_files` + `sys.dm_os_volume_stats` with longest mount-point match | **Yes** *(until M0.3/M0.5)* |
| `M0-R03` | Placeholder SQL integration harness | High | **Fixed in Code (Execution Pending `M0.3`)** | Genuine executable `scripts/ops/Test-SqlRestoreDrillIntegration.ps1` committed | **Yes** *(until M0.3)* |
| `M0-R04` | Caller-supplied policy hash trust anchor | High | **Fixed in Code (`30/30` unit/static)** | `Resolve-TrustedPolicyAnchorSha256` reads independent env var or anchor file | No *(verify ops process in M0.5)* |
| `M0-R05` | Missing `allowedPurpose` / prefix validation | Medium | **Fixed in Code (`30/30` unit/static)** | `Test-ServerAgainstTrustedPolicy` validates `allowedPurpose` & `allowedDestinationDbPrefix` | No |
| `M0-R06` | Unverified migration array provenance | High | **Fixed in Code (`30/30` unit/static)** | `Get-ExpectedMigrationsFromGitCommit` derives exact `49` IDs via `git ls-tree` from `a69aabd` | No |
| `M0-R07` | Corrupt `backup-sql-m021-remediation.patch` | Medium | **Fixed Directly in `scripts/ops/backup-sql.sh`** | `M0-R16`, `M0-R17`, `M0-R18` applied directly; CI `backup-ops-tests` will run `bash -n` & `test-backup-ops.sh` | No |
| `M0-R08` | Mixing unit/static and live recovery evidence | Medium | **Fixed in Code & Checkpoint** | Explicit `evidenceCategory` tagging across scripts and docs | No |
| `M0-OP1` | No real isolated backup restore drill or `DBCC CHECKDB` | Critical | **Open — `NOT EXECUTED`** | Execute `M0.5` with real backup chain & isolated non-prod SQL target | **Yes** |
| `M0-OP2` | No live physical DB & data-quality audit (`M0.4`) | Critical | **Open — `NOT EXECUTED`** | Execute authorized read-only audit on representative/target DB | **Yes** |
| `M0-OP3` | RPO / RTO **NOT DEFINED** | High | **Open — `NOT DEFINED`** | Owner sign-off required in `M0.6` | **Yes** |
| `M0-OP4` | `ADR-018` & Target ERD remain `Proposed` | High | **Open** | Owner technical approval required in `M0.6` | **Yes** |
