# M0 — Risk Register (M0.3 Updated)

**Verified `main` SHA:** `a69aabd3a4354bbf321109aea13b1d9a2b0bc152`  
**Feature Branch:** `feature/m0-2-3-final-restore-hardening`  
**Overall M0 Gate:** **HOLD**

| ID | Risk | Severity | M0.3 Status | Evidence / Next Action | Blocking M1? |
|---|---|---|---|---|---|
| `M0-R01` | Encryption metadata misclassification (`NO_ENCRYPTION`) & missing `EncryptorThumbprint` match | High | **Fixed in Code (`37/37` unit/static)** | `Get-BackupEncryptionState` + `Test-CertificateThumbprintMatch` in `RestoreSafetyLib.ps1`; live container test pending | **Yes** *(until M0.3/M0.5)* |
| `M0-R02` | Linux `dm_os_volume_stats.volume_mount_point` returns `NULL` | High | **Fixed in Code (`37/37` unit/static)** | Linux container `df -PB1` probe (`Parse-LinuxDfAvailableBytes`); live container test pending | **Yes** *(until M0.3/M0.5)* |
| `M0-R03` | Integration harness ran side effects before target preflight | High | **Fixed in Code (`37/37` unit/static)** | Full preflight (anchor, policy, `master`, identity, SQL 2022, collisions) before `CREATE DATABASE`; live run pending Docker | **Yes** *(until M0.3)* |
| `M0-R04..R06` | Trust anchor, policy `allowedPurpose`/prefix, Git migration provenance | High | **Fixed in Code (`37/37` unit/static)** | Shared `RestoreSafetyLib.ps1` + `git ls-tree` provenance verified (`49` migrations on `a69aabd`) | No |
| `M0-R07` | `backup-sql.sh` remediation (`M0-R16..M0-R18`) | Medium | **Verified in CI (`51034245616`)** | `Backup Operations Security & Integrity Tests` **PASS** on GitHub Actions Ubuntu runner | No |
| `M0-R08` | Mixing unit/static and live recovery evidence | Medium | **Fixed in Code & Checkpoint** | Explicit `evidenceCategory` tagging enforced | No |
| `M0-OP1` | No real isolated backup restore drill or `DBCC CHECKDB` | Critical | **Open — `NOT EXECUTED`** | Execute `M0.5` with real backup chain & isolated non-prod SQL target | **Yes** |
| `M0-OP2` | No live physical DB & data-quality audit (`M0.4`) | Critical | **Open — `NOT EXECUTED`** | Execute authorized read-only audit on representative/target DB | **Yes** |
| `M0-OP3` | RPO / RTO **NOT DEFINED** | High | **Open — `NOT DEFINED`** | Owner sign-off required in `M0.6` | **Yes** |
| `M0-OP4` | `ADR-018` & Target ERD remain `Proposed` | High | **Open** | Owner technical approval required in `M0.6` | **Yes** |
