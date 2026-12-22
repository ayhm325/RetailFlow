# RetailFlow — Backup and Restore Runbook (M0.2.3 Final)

**Status:** Hardened implementation committed on `feature/m0-2-3-final-restore-hardening`; live M0.3 SQL integration & M0.5 operational restore drill remain **`NOT EXECUTED`**.  
**Baseline `main`:** `a69aabd3a4354bbf321109aea13b1d9a2b0bc152`

## Scripts
- `scripts/ops/Invoke-SqlRestoreDrill.ps1` — Isolated real-backup restore validator.
- `scripts/ops/Test-InvokeSqlRestoreDrill.ps1` — Unit & static regression tests (`30/30 PASS`).
- `scripts/ops/Test-SqlRestoreDrillIntegration.ps1` — Genuine disposable SQL Server integration harness (`M0.3`).
- `scripts/ops/restore-target-policy.example.json` — Non-production target policy template (`ownerApproved: false`).

## Enforced Controls
1. **Encryption state (`M0-R01`):** `NO_ENCRYPTION` / blank -> `Unencrypted`; valid `AES_*` / `TRIPLE_DES_3KEY` + `CERTIFICATE`/`ASYMMETRIC KEY` + `EncryptorThumbprint` -> `Encrypted`; ambiguous -> fail closed.
2. **Actual destination volume capacity (`M0-R02`):** Resolves longest `volume_mount_point` match from `sys.master_files CROSS APPLY sys.dm_os_volume_stats` per destination directory.
3. **Independent trust anchor (`M0-R04`):** Policy SHA-256 must match `RETAILFLOW_TRUSTED_POLICY_SHA256` or `-TrustedPolicyAnchorFile` (owner-controlled).
4. **Policy field enforcement (`M0-R05`):** Validates `ownerApproved: true`, `serverName`, `machineName`, `instanceName`, `environment`, `allowedPurpose`, and optional `allowedDestinationDbPrefix`.
5. **Migration provenance (`M0-R06`):** Derives expected ordered Migration IDs directly from exact 40-char `-ExpectedBaselineSha` via read-only `git ls-tree`.
6. **Zero-error `DBCC CHECKDB`:** Omits `NO_INFOMSGS`, captures `InfoMessage` stream, requires explicit `0 allocation errors and 0 consistency errors` summary for exact destination DB.
7. **Safety invariants:** `Microsoft.Data.SqlClient`, TLS mandatory by default, control DB `master` verified via `SqlConnectionStringBuilder` + `SELECT DB_NAME()`, never `WITH REPLACE`, never `REPAIR_ALLOW_DATA_LOSS`, never auto-drops restored DB.

## Evidence Categories (`M0-R08`)
- `UNIT_STATIC`: `Test-InvokeSqlRestoreDrill.ps1` — does **not** prove SQL Server behavior.
- `SQL_INTEGRATION`: `Test-SqlRestoreDrillIntegration.ps1` — proves tool behavior against disposable DBs (`M0.3`).
- `OPERATIONAL_RESTORE`: Authorized real backup restore drill (`M0.5`) — required to close `M0-R01` and move M0 toward `GO`.
