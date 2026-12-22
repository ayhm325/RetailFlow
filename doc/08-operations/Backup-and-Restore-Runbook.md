# RetailFlow — Backup and Restore Runbook (M0.3 Synchronized)

**Status:** Hardened implementation on `feature/m0-2-3-final-restore-hardening` (`48/48` `UNIT_STATIC` **PASS**); live `M0.3` SQL 2022 integration **`BLOCKED`** (Docker daemon stopped); `M0.5` operational restore **`NOT EXECUTED`**.  
**Baseline `main`:** `a69aabd3a4354bbf321109aea13b1d9a2b0bc152`

## Authoritative Scripts
- `scripts/ops/RestoreSafetyLib.ps1` — Single source of truth for environment allowlist (`IsolatedRestore`, `Staging`, `LocalDev`, `NonProdRestore`, `DisposableIntegration`), identifier/DB guards, 20-byte binary thumbprint conversion, unified encryption classification (`CERTIFICATE` only; `ASYMMETRIC KEY` explicitly `UnsupportedEncryptor`), shared TLS preflight (`DisposableIntegration` forbids `TrustServerCertificate=True`), ownership-verified cleanup gate, and Docker container identity binding.
- `scripts/ops/Invoke-SqlRestoreDrill.ps1` — Real-backup restore validator (uses `RestoreSafetyLib.ps1`, never `WITH REPLACE`, never `REPAIR_ALLOW_DATA_LOSS`, requires explicit `0/0` `DBCC CHECKDB` summary, Git-derived 40-char SHA migration provenance, never auto-drops restored DB).
- `scripts/ops/Test-SqlRestoreDrillIntegration.ps1` — Ownership-safe disposable SQL Server 2022 integration harness (full 128-bit GUID RunId, extended-property ownership markers, all-resource preflight before DDL, atomic JSON evidence).
- `scripts/ops/Test-InvokeSqlRestoreDrill.ps1` — Unit & static regression suite (**`Passed=48, Failed=0`**).
- `scripts/ops/restore-target-policy.example.json` & `scripts/ops/disposable-integration-policy.example.json` — Non-authorizing templates (`ownerApproved: false`).

## Supported Contracts
- **Encryption:** `CERTIFICATE` only. `NO_ENCRYPTION`/blank = `Unencrypted`; `ASYMMETRIC KEY` = `UnsupportedEncryptor` (rejected). `sys.certificates.pvt_key_encryption_type` must be `MK`, `PW`, or `SK` (never `NA`/`NO_PRIVATE_KEY`) and 20-byte `EncryptorThumbprint` must match.
- **Capacity:** Windows uses `sys.master_files CROSS APPLY sys.dm_os_volume_stats` longest-prefix match; Linux containers use `df -PB1` inside the **identity-verified immutable container ID** (`Test-DockerContainerIdentity`).
- **Evidence Categories:** `UNIT_STATIC` (`48/48 PASS`) ≠ `SQL_INTEGRATION` (`BLOCKED`) ≠ `OPERATIONAL_RESTORE` (`NOT EXECUTED`).
- **Migration Fixture:** Integration harness labels synthetic `__EFMigrationsHistory` strictly as `SYNTHETIC_MIGRATION_FIXTURE` (not `M0.4`).
