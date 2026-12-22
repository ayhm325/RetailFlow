# RetailFlow — Engineering Continuity Checkpoint

**Document:** `Engineering-Continuity-Checkpoint.md` *(Project Root)*  
**Project:** `ayhm325/RetailFlow`  
**Updated:** `2026-12-22`  
**Verified `origin/main` SHA:** `a69aabd3a4354bbf321109aea13b1d9a2b0bc152`  
**Active Feature Branch:** `feature/m0-2-3-final-restore-hardening` *(PR `#111`, OPEN / unmerged; local commits ahead, NOT pushed per directive)*  
**Overall M0 Readiness:** **HOLD** | **M1 Target-Model Migration:** **BLOCKED**

---

## Workstream Status

| Workstream | Status | Evidence |
|---|---|---|
| **M0.2.3 Source Remediation** | **PASS** | All `F-01`–`F-09` remediated in `RestoreSafetyLib.ps1`, `Invoke-SqlRestoreDrill.ps1`, `Test-SqlRestoreDrillIntegration.ps1`; `backup-sql.sh` CI `backup-ops-tests` **SUCCESS** |
| **Unit / Static Verification (`UNIT_STATIC`)** | **PASS** | `scripts/ops/Test-InvokeSqlRestoreDrill.ps1` -> **Exit `0` (`Passed=48, Failed=0`)** |
| **M0.3 SQL Server 2022 Integration (`SQL_INTEGRATION`)** | **BLOCKED** | Docker Desktop daemon not running locally; local SQL Server 2025 forbidden |
| **M0.4 Physical Database Audit** | **NOT EXECUTED** | Pending authorized read-only access |
| **M0.5 Real Operational Restore Drill** | **NOT EXECUTED** | `RECOVERABILITY NOT PROVEN` |
| **M0.6 Governance Sign-off** | **NOT APPROVED** | RPO/RTO `NOT DEFINED`; `ADR-018` / Target ERD `Proposed` |

---

## Contract Summary (Synchronized)

- Single authoritative helper library: `scripts/ops/RestoreSafetyLib.ps1` (supports `DisposableIntegration` consistently; zero duplicates in `Invoke-SqlRestoreDrill.ps1`).
- Encryption contract: **`CERTIFICATE` only** (`NO_ENCRYPTION` = `Unencrypted`; `ASYMMETRIC KEY` = `UnsupportedEncryptor`; `pvt_key_encryption_type` must be `MK`/`PW`/`SK`, never `NA`; 20-byte `byte[]` `EncryptorThumbprint` converted via `BitConverter`).
- Database ownership: 128-bit GUID RunId + SQL Server extended-property markers (`RetailFlow.M0.RunId` / `ResourceRole`); never drops unmarked DBs or collision sentinels.
- TLS: Shared `Test-SqlConnectionPreflight` enforced before DDL; `DisposableIntegration` never permits `TrustServerCertificate=True`.
- Docker identity: `Test-DockerContainerIdentity` binds immutable 64-hex container ID, `State.Running`, SQL Server 2022 image, and `Hostname == MachineName`.
- Evidence: Atomic JSON manifest (`evidenceCategory = SQL_INTEGRATION`); synthetic migrations labeled `SYNTHETIC_MIGRATION_FIXTURE`.

## Immediate Next Authorized Task

Start **Docker Desktop** (pinned official SQL Server 2022 Linux container), authorize pushing local commits to PR `#111`, and execute `scripts/ops/Test-SqlRestoreDrillIntegration.ps1` to produce genuine `SQL_INTEGRATION` evidence. **Do not merge PR `#111` or start M1.**
