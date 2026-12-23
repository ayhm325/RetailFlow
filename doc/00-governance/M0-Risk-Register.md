# M0 — Risk Register (M0.3 Remediated)

**Verified `origin/main` SHA:** `c079cde96610dceec51bcf725bfccac2cbe7e381` (PR `#111` merged @ `5300cfb`, PR `#117` merged @ `c079cde`)  
**Remediation Branch:** `fix/m0-3-final-integration-harness`  
**Verified Unit/Static Count:** **`89/89 PASS`** | **Overall M0 Gate:** **HOLD**

| ID | Risk | Severity | Status | Evidence / Action | Blocking M1? |
|---|---|---|---|---|---|
| `F-01` | Unsafe destination DB cleanup | Critical | **Fixed in Code (`48/48` PASS; live SQL BLOCKED)** | 128-bit RunId + extended-property ownership markers + `Test-DatabaseOwnershipForCleanup` | **Yes** *(until M0.3 live)* |
| `F-02` | Backup file overwrite / cleanup asymmetry | High | **Closed in Code (`48/48` PASS; live SQL BLOCKED)** | Per-run isolated dir + `.run-owner` marker, no `WITH INIT`, child-process execution, ownership-verified Linux/Windows file cleanup | **Yes** *(until M0.3 live)* |
| `F-03` | Duplicate `Test-NonProductionEnvironment` | High | **Closed in Code (`48/48` PASS)** | Single source in `RestoreSafetyLib.ps1` | No |
| `F-04` | Unsafe `EncryptorThumbprint` string cast | Critical | **Closed in Code (`48/48` PASS)** | `Convert-ThumbprintBytesToHex` (20-byte `byte[]`, PS 5.1 & 7) | No |
| `F-05` | Encryption support & `pvt_key_encryption_type` | High | **Closed in Code (`48/48` PASS)** | `CERTIFICATE` only; `NA`/`NO_PRIVATE_KEY` rejected; `ASYMMETRIC KEY` rejected | No |
| `F-06` | Late TLS validation in harness | High | **Closed in Code (`48/48` PASS)** | Shared `Test-SqlConnectionPreflight` before connect; no bypass for `DisposableIntegration` | No |
| `F-07` | Unbound Docker container name | High | **Closed in Code (`48/48` PASS; live BLOCKED)** | `Test-DockerContainerIdentity` binds immutable 64-hex ID & `MachineName` | **Yes** *(until M0.3 live)* |
| `F-08` | Incomplete resource collision preflight | High | **Closed in Code** | All 6 planned DB names collision-checked before DDL | No |
| `F-09` | Unused `EvidenceOutputPath` | Medium | **Closed in Code (`89/89` PASS)** | Append-only `events.jsonl` + non-overwriting atomic publish (`SQL_INTEGRATION`) | No |
| `F-10`–`F-18` | M0.3 integration harness reliability, ownership reconciliation, DB/file manifests, volume capacity aggregation, Docker digest authenticity, evidence non-overwrite, mandatory encryption gate | Critical / High | **Fixed in Code (`89/89` PASS; live SQL `BLOCKED`)** | See [M0.3-Final-Independent-Verification-Report.md](./M0.3-Final-Independent-Verification-Report.md) | **Yes** *(until M0.3 live)* |
| `M0-OP1` | No real operational restore drill (`M0.5`) | Critical | **Open — `NOT EXECUTED`** | `RECOVERABILITY NOT PROVEN` | **Yes** |
| `M0-OP2` | No live physical DB audit (`M0.4`) | Critical | **Open — `NOT EXECUTED`** | Pending authorized read-only access | **Yes** |
| `M0-OP3` | RPO / RTO **NOT DEFINED** (`M0.6`) | High | **Open — `NOT DEFINED`** | Owner approval required | **Yes** |
| `M0-OP4` | `ADR-018` / Target ERD `Proposed` (`M0.6`) | High | **Open** | Owner approval required | **Yes** |
