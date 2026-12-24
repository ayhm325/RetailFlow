# M0 — Risk Register (M0.3 Remediated)

**Verified Review Baseline:** `7bd190995f389da559494eef3b29229a21afebdb`  
**Remediation Branch:** `fix/m0-3-final-acceptance-integrity-closure`  
**Verified Unit/Static Count:** **`121/121 PASS`** | **Overall M0 Gate:** **HOLD**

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

---

## Dated Status Addendum (`2026-12-23` — M0.6 Preparation)

> Historical rows above are preserved unchanged from the `7bd1909` baseline. Current operational state is tracked in `Engineering-Continuity-Checkpoint.md` and the M0.5/M0.6 records.

- **`M0-OP1` (M0.5):** Local technical restore drill **`PASS`** (`e148053`, `41ad896`, `851d5ae`); `PRODUCTION_READINESS` remains **`BLOCKED`** (see [M0.5-Remaining-Production-Gaps.md](./M0.5-Remaining-Production-Gaps.md)).
- **`M0-OP2` (M0.4):** Phase A + Supplemental Security Review **`COMPLETED`** (`ddce80f`, `e96e087`).
- **`M0-OP3` (M0.6 — RPO/RTO):** **`OPEN — NOT DEFINED`**. Draft tiered recommendations prepared in [M0.6-M0-OP3-RPO-RTO-Decision-Analysis.md](./M0.6-M0-OP3-RPO-RTO-Decision-Analysis.md); owner-approved fields intentionally blank. **Still blocking M1.**
- **`M0-OP4` (M0.6 — `ADR-018`):** **`OPEN — PENDING_FORMAL_PACKAGE_ACCEPTANCE`**. The 2026-12-23 Option E recommendation is historical and superseded where it conflicts with accepted ADR-019 D1–D6, especially Model C. All surviving original ADR-018 decision clauses 1–5 and 13 now have owner approval within their recorded scopes; the complete document package remains `Proposed` pending final consistency review and separate formal package acceptance. **Still blocking M1.**
- **Unsigned Decision Record:** [M0.6-Owner-Governance-Decision-Record.md](./M0.6-Owner-Governance-Decision-Record.md) & [M0.6-Governance-Decision-Matrix.csv](./M0.6-Governance-Decision-Matrix.csv).


## Dated Status Addendum (2026-12-24 — Post-ADR-019)

The Project Owner accepted [ADR-019](../02-architecture/adr/ADR-019-ADR-018-Model-C-Amendment.md) as a partial amendment of ADR-018 Decisions 6–12. The earlier Option E recommendation in the 2026-12-23 preparation note is historical and is no longer the current target where it assumes Store-owned canonical Catalog/Product data; accepted ADR-019 D3 establishes Model C. D1–D6 are accepted. Original ADR-018 Decisions 2 and 5 received scoped owner-approved clarifications on 2026-12-24, and original Decisions 1, 3, 4, and 13 were explicitly owner-approved on 2026-12-24. Formal full-package acceptance and the final cross-document review remain outstanding.

- `M0-OP4`: remains **OPEN — PENDING_FORMAL_PACKAGE_ACCEPTANCE** until final consistency review and separate formal acceptance of the complete ADR-018 document package. See [Post-ADR-019 Architecture Review](./ADR-018-Post-ADR019-Architecture-Review.md).
- `ADR-018`: remains **PROPOSED** as a complete package.
- `ADR-018-F-01`: **CLOSED** (ADR-record authority contradiction only).
- `M0`: **HOLD**; `M1`: **BLOCKED**; `PRODUCTION_READINESS`: **BLOCKED**.
- The separate risk-register `F-01` (Unsafe destination DB cleanup) remains Critical and is not changed by ADR-019 or this documentation update.

This addendum does not accept the full ADR-018 package, authorize M0 GO, authorize M1 planning/implementation, or change any operational risk status.
