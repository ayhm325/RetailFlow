# RetailFlow Security Assurance Program (Governance & Lifecycle)


> **مصالحة مصدر 2026-12-09:** هذه الوثيقة تتضمن لقطة أقدم من `RetailFlow-Audit.zip`، وليست دليلاً على حالة الأرشيف الحالي. المصدر الحالي يضم React/TypeScript في `web/`، ويحمل تحديثات Health وIf-Match وSupply Chain في [Security-Implementation-Update-2026-12-09.md](./Security-Implementation-Update-2026-12-09.md). لا تُعد أرقام ASVS أو حالات CI القديمة إعادة تحقق حالية؛ لا يوجد `.git` داخل ZIP ولا تم تشغيل الاختبارات في بيئة هذه المراجعة.

## 2026-12-16 current codebase reconciliation

Since the historical `2026-12-04` and `2026-12-09` snapshots, the codebase now implements and verifies: protected Health diagnostics (`/health/ready/details` MFA-gated), strict RFC 9110 `If-Match`, `web/` npm audit/SBOM/CodeQL JS/TS, `MerchantOwner` mandatory TOTP MFA, and `WP-SEC-A..E` (`2026-12-16`: Login-CSRF `IsSameOriginIfPresent` on all unsafe routes, `RouteAuthorizationMatrixTests`, distributed `GlobalLimiter` via `RedisHttpPartitionRateLimiter` + HMAC-hashed IP keys, `Clear-Site-Data: "cookies", "storage"` on logout, `retailflow.csrf.rejections`, `OpenApiContractInventoryTests`, and [Incident-Response-Runbook.md](../08-operations/Incident-Response-Runbook.md)). **Production sign-off remains withheld** until live operational, multi-instance Redis, OTLP/SIEM, load, CI `frontend-e2e`, and legal PDPL gates are satisfied. See [Security-Assessment-and-Remediation-Plan.md](./Security-Assessment-and-Remediation-Plan.md) and [Security-Sign-Off.md](./Security-Sign-Off.md).

---


**Program Version:** `1.2.3` (Source archive security hardening update, 2026-12-09)<br>
**Repository:** `ayhm325/RetailFlow`
**Current source provenance:** `RetailFlow-Audit.zip` (uploaded 2026-12-09; ZIP contains no `.git`, therefore no branch/commit SHA can be asserted)<br>
**Runtime Baseline:** `.NET 10` (`SDK 10.0.404` in `global.json`) / `ASP.NET Core 10` / `EF Core 10` (`10.0.15`) / `SQL Server 2022`
**Governing Engineering Methodology:** `RetailFlow Engineering Methodology v1.3` (operational summary in [RetailFlow_Consolidated_Engineering_Execution_Pack_v1.0.md](../05-data/RetailFlow_Consolidated_Engineering_Execution_Pack_v1.0.md#L73-L120); standalone PDF maintained outside the repository)
**Approved Security Target:** **OWASP ASVS `5.0.0` — Level 2** *(with selective Level 3 controls where justified by threat model and business risk)*  
**Last Updated:** `2026-12-09`

---

> [!NOTE]
> **Governance charter retained; implementation-status sections are a historical snapshot.** This version was last updated on 2026-12-04 against `feature/wp-b-supply-chain` @ `1a20b7a6d95e46837a7afdd270742c3213be1dcd`. The current Product baseline is `main` @ `7c6ebd4ed24c3358083140a1adc85f615a93e960`, which includes the React/TypeScript application under `web/` and newer CI evidence. For present findings and remediation order, use [Security-Assessment-and-Remediation-Plan.md](./Security-Assessment-and-Remediation-Plan.md). Reconcile the ASVS applicability/verification matrix before reusing its historical counts or marking current requirements Verified.



## Section 1 — Program Charter

### 1.1 Purpose
The RetailFlow Security Assurance Program establishes a durable, evidence-driven governance framework that controls all security assessment, remediation, verification, and production-readiness activities across RetailFlow. It extends — and never replaces or contradicts — `RetailFlow Engineering Methodology v1.3`.

### 1.2 Approved Security Target & Product Owner Decision
- **Approved Target:** The Product Owner has explicitly approved **OWASP Application Security Verification Standard (ASVS) `5.0.0` — Level 2** as RetailFlow's security objective.
- **Included Scope:**
  - All applicable **ASVS 5.0.0 Level 1** requirements.
  - All applicable **ASVS 5.0.0 Level 2** requirements.
  - **Selected Level 3 controls** when explicitly justified by RetailFlow's threat model and business risk (e.g., high-privilege `PlatformAdmin` protections). Selecting individual Level 3 controls does **not** mean RetailFlow is targeting full ASVS Level 3 compliance.
- **Requirement Identifier Format:** Use versioned identifiers such as `v5.0.0-1.2.5` (or `V1.2.5` under ASVS `5.0.0`).
- **Objective vs. Compliance:** The approved ASVS target is a **security objective**, not proof that RetailFlow currently satisfies it. OWASP does not issue official certification through this internal assessment.

### 1.3 Program Scope & Out-of-Scope
- **In Scope:**
  - Product Host (`src/RetailFlow.Api`, `RetailFlow.Application`, `RetailFlow.Domain`, `RetailFlow.Infrastructure`).
  - Product test suites (`tests/RetailFlow.Api.IntegrationTests`, `tests/RetailFlow.Domain.UnitTests`).
  - CI/CD security controls (`.github/workflows/ci.yml`), configuration, EF Core migrations, SQL Server 2022 security, and operational readiness gates.
  - Current React/TypeScript source under `web/`, plus the Same-Origin Product Host integration and browser behavior. The archive contains `web/`; it does not by itself prove that the built assets are published into `wwwroot/` in Production.
- **Out of Scope (Non-Product / Experimental):**
  - `experiments/IdentitySpike/` and `experiments/SessionTransportSpike/` are PoCs and are **never** treated as Product Host security evidence.
  - Third-party OAuth/OIDC federation, stateless JWT APIs, and WebRTC are out of current architectural scope unless introduced by an accepted ADR.

### 1.4 Business & Technical Objectives and Success Criteria
- **Objectives:** Protect multi-tenant store isolation (`StoreId`), customer/merchant/admin identities, `PlatformAdmin` blast radius, checkout/inventory integrity, cryptographic keys, and production availability.
- **Success Criteria:** Every applicable ASVS `5.0.0` L1/L2 requirement is backed by traceable code, configuration, and reproducible test/CI/operational evidence; all `P0` production gates are closed or have explicit Product Owner risk acceptance; and no unverified claim is marked `Verified`.

### 1.5 Core Definitions (Non-Interchangeable Concepts)
1. **Security Requirement:** A normative statement from `ASVS 5.0.0` defining *what* must be true.
2. **Security Implementation:** Actual source code, EF configuration, middleware, or infrastructure configuration in `src/` or deployment manifests.
3. **Verification Evidence:** Reproducible proof (exact test execution, CI run on exact SHA, independent review, or operational drill) demonstrating that the implementation satisfies the requirement.
4. **Risk Acceptance:** An explicit, documented Product Owner decision to tolerate a known, unmitigated risk with defined scope, compensating controls, and review date. Risk acceptance is **not** verification.
5. **Production Readiness:** Evidence that the system and its operational environment (TLS, DB least privilege, TDE, certs, SMTP, monitoring, backup/restore) are ready for live traffic.
6. **External Certification / Independent Assessment:** Formal third-party audit or penetration test; internal engineering verification does not constitute external certification.

---

## Section 2 — System Scope and Security Boundaries

The table below is a reconciled summary using the uploaded 2026-12-09 source archive. Earlier branch/commit-specific statuses remain historical and must not be interpreted as proof about this ZIP:

| Component / Boundary | Current Status | Evidence Anchor |
|---|---|---|
| **Product API Host (`.NET 10` Minimal APIs)** | **Implemented** | `src/RetailFlow.Api/Program.cs`, `Hosting/ProductHostExtensions.cs` |
| **ASP.NET Core Identity & Tenancy Scope** | **Implemented** | `ScopedUserStore.cs`, `ScopedRoleStore.cs`, `RetailFlowIdentityScopeMiddleware.cs`, [ADR-006](../02-architecture/adr/ADR-006-ASP.NET-Core-Identity-Adoption.md) |
| **Authentication, MFA & Passwords** | **Implemented** *(`RequireConfirmedEmail=true`; non-enumerating `/auth/register` `200 OK`; `15..128` `Rune` + NFC + legacy `SuccessRehashNeeded` + HIBP k-Anonymity `Add-Padding: true` 5s timeout fail-closed; TOTP MFA for `PlatformAdmin`; Passkeys deferred)* | `AuthService.cs`, `AuthEndpoints.cs`, `RetailFlowPasswordHasher.cs`, `RetailFlowPasswordValidator.cs`, `HibpCompromisedPasswordChecker.cs`, `TotpCryptoHelper.cs` |
| **Cookie Auth & SQL Session Ticket Store** | **Implemented** | `__Host-RetailFlow.Session`, `SqlSessionTicketStore.cs`, `RetailFlowCookieEvents.cs`, [ADR-004](../02-architecture/adr/ADR-004-Cookie-Authentication-and-Server-Side-Tickets.md) |
| **Multi-Tenant Data Isolation** | **Implemented** | `TenantClaimMatchEndpointFilter`, service `StoreId`/`CustomerId` filters, composite FKs (`WP-03`, `WP-04`, `WP-05M`), [ADR-003](../02-architecture/adr/ADR-003-Store-Scoped-Tenancy.md) |
| **SQL Server 2022 & EF Core 10** | **Implemented** *(Code/Migrations)* / **Operational Pending** *(Least Privilege, TLS, TDE, Backup/Restore)* | `RetailFlowDbContext.cs`, `ConnectionStringResolver.cs`, [ADR-002](../02-architecture/adr/ADR-002-SQL-Server-and-EF-Core.md), `GAP-011` |
| **Checkout, Orders, Inventory & Concurrency** | **Implemented** *(Load testing pending)* | `CheckoutService.cs`, `CartService.cs`, `OrderService.cs`, [ADR-005](../02-architecture/adr/ADR-005-Checkout-Idempotency-and-Inventory-Reservation.md), `GAP-018` |
| **Email Cooldown & Durable Outbox** | **Implemented** *(Production SMTP & fingerprint secret pending)* | `SqlEmailCooldownStore.cs`, `EmailOutboxProcessor.cs`, [ADR-008](../02-architecture/adr/ADR-008-SQL-Backed-Email-Cooldown-and-Atomic-Reservation.md), [ADR-009](../02-architecture/adr/ADR-009-Durable-SQL-Email-Outbox.md), `GAP-009` |
| **Data Protection (`DataProtectionKeys`)** | **Implemented in Code** *(Production X.509 cert provisioning & rotation ops pending)* | `DataProtectionSetup.cs`, `GAP-004` |
| **Rate Limiting & Abuse Prevention** | **Implemented in Code (Live Redis Pending)** *(`RedisAccountRateLimiter` via `StackExchange.Redis` 3.5.0, atomic Lua sliding window + TTL, HMAC-SHA256 keys, `Retry-After`, fail-closed `503` in Production; `InMemoryAccountRateLimiter` only when `UseRedis=false` or non-Production without Redis; live Redis server not tested locally)* | `RedisAccountRateLimiter.cs`, `InMemoryAccountRateLimiter.cs`, `DependencyInjection.cs`, `RetailFlowExceptionHandler.cs`, [SEC-CODE-03-Rate-Limiting-Architecture-Decision.md](./SEC-CODE-03-Rate-Limiting-Architecture-Decision.md) |
| **CI/CD & Software Supply Chain** | **Implemented (Wave 1 + WP-B Local)** *(NuGet JSON vuln scan clean including `StackExchange.Redis` `3.5.0`, Gitleaks, CodeQL C#, CycloneDX SBOM, Action SHA pinning, `packages.lock.json` in `Api`/`Infrastructure`/`IntegrationTests`)* | `.github/workflows/ci.yml`, `.github/workflows/security-supply-chain.yml`, [SEC-SUPPLY-01-Supply-Chain-Security-Assessment.md](./SEC-SUPPLY-01-Supply-Chain-Security-Assessment.md) |
| **React Frontend (Same-Origin SPA)** | **Source Implemented under `web/`; Product Host artifact/deployment and browser contract verification Pending** | `web/package.json`, `web/package-lock.json`, `web/src/`, `.github/workflows/ci.yml`, `GAP-006` |
| **Production Infrastructure & Monitoring** | **Unknown / Operational Pending** *(No deployment manifests, OTLP/SIEM, or restore drills in repo)* | `GAP-011`, `GAP-015`, `GAP-018` |

---

## Section 3 — Governance and Decision Authority

| Role | Explicit Responsibilities & Boundaries |
|---|---|
| **Product Owner** | Approves security objectives (`ASVS 5.0.0 L2`); accepts or rejects Risk Acceptance proposals; approves material scope, product policy (`RequireConfirmedEmail`, Passkeys, thresholds), and production-impacting decisions; authorizes commits, pushes, PRs, merges, and deployments. |
| **Security Engineering Lead** | Maintains this program; performs official-source research and root-cause investigation; proposes architecture/remediation decisions; enforces evidence quality; tracks dependencies, risks, and unresolved Owner Decisions; recommends acceptance or rejection of completion claims. |
| **Implementation Agent** | Implements **only** the approved Work Package scope; follows TDD (`RED → GREEN → REFACTOR`) and `RetailFlow Engineering Methodology v1.3`; reports exact changed files, test commands, failures, and deviations; must never expand scope or self-approve security exceptions. |
| **Independent Reviewer** | Reviews security-sensitive diffs and evidence separately from the implementation activity; verifies that tests actually prove the requirement; identifies false positives, false negatives, and missing verification. **An implementation activity is never treated automatically as independent verification.** |

---

## Section 4 — Applicability and Verification Model

Applicability and Verification are **strictly independent dimensions**.

### 4.1 Applicability Disposition
- **`Applicable`**: Requirement applies to RetailFlow's current architecture and scope.
- **`Conditional`**: Requirement applies only if a specific capability, technology, or deployment model is active (e.g., browser delivery of the current React/TypeScript client under `web/`, binary file upload, OAuth/OIDC).
- **`Not Applicable`**: Requirement is outside RetailFlow's architecture with documented rationale (e.g., WebRTC `V17`, stateless JWT `V9`).
- **`Undetermined`**: Applicability requires further architectural or operational investigation.

### 4.2 Verification Status
- **`Not Started`**: Assessment of the requirement has not begun.
- **`Not Implemented`**: Applicable requirement has no implemented control in Product Host.
- **`Partially Verified`**: Control is partially implemented, or implemented without complete test/CI/operational evidence.
- **`Verified`**: Implemented and proven by appropriate, reproducible evidence for that exact requirement.
- **`Blocked`**: Cannot proceed or verify due to a missing prerequisite, external dependency, or unresolved Owner Decision.
- **`Accepted Risk`**: Product Owner has formally accepted the gap/risk; **does not mean `Verified`**.

### 4.3 Mandatory Verification Rules
1. `Conditional` requirements are **not** automatically `Verified`.
2. `Not Applicable` requirements are **not** implemented security controls.
3. `Accepted Risk` does **not** mean `Verified`.
4. `Blocked` does **not** mean `Verified`.
5. A passing automated test does not automatically prove a complex authorization or business-logic requirement.
6. Generic evidence must never be mapped blindly to unrelated ASVS requirements.
7. Every `Applicable` requirement requires evidence specific to that requirement before being marked `Verified`.
8. `Applicable` requirements lacking adequate evidence remain incomplete (`Partially Verified` or `Not Implemented`).

### 4.4 Required Evidence Schema per Verification Claim
Every verification claim in [ASVS-5.0-Security-Requirements-Matrix.md](./ASVS-5.0-Security-Requirements-Matrix.md) must record:
1. Exact requirement ID (e.g., `v5.0.0-V6.2.1`).
2. Official requirement text.
3. Applicability rationale.
4. Actual code/configuration location.
5. Relevant architecture or threat-model reference.
6. Test file and exact test method name (where applicable).
7. Test execution result.
8. Commit SHA.
9. Environment (Local / CI SQL Server 2022 / Production-like).
10. Verification date.
11. Reviewer.
12. Remaining limitations.

### 4.5 Authoritative Reference Framework & Source Integrity
| Role | Authoritative Source | Version / URL | Governance Rule |
|---|---|---|---|
| **Security Requirements** | **OWASP ASVS** | `5.0.0` (`v5.0.0_release`, 2025-05-30) — https://github.com/OWASP/ASVS/releases/tag/v5.0.0_release | Primary normative standard. **Verified Integrity (Stage 1):** Official `v5.0.0_release` asset `OWASP_Application_Security_Verification_Standard_5.0.0_en.csv` has verified SHA-256 `6124dba176dc563f66363a11ae0c47f9b86b8a4a84c66a793670bd196ed86cd5` (previously observed `f6668739...` belonged to the unversioned `latest` preview release and was replaced). |
| **Security Testing Methodology** | **OWASP WSTG** | `v4.2` (Stable) — https://owasp.org/www-project-web-security-testing-guide/v42/ | Repeatable test scenarios using versioned IDs (e.g., `WSTG-v42-INFO-02`). WSTG 5.0 draft material is supplementary only. |
| **Implementation Guidance** | **OWASP Cheat Sheet Series** | https://cheatsheetseries.owasp.org/ | Practical implementation guidance; record exact page, retrieval date, and supported decision in [Standards-and-References.md](../11-references/Standards-and-References.md). |
| **Secure SDLC** | **NIST SP 800-218 (SSDF)** | `v1.1` (Final) — https://csrc.nist.gov/pubs/sp/800/218/final | Lifecycle & supply-chain governance; does not replace ASVS. |
| **Platform & DB** | **Microsoft Learn** | `.NET 10` / `ASP.NET Core 10` / `EF Core 10` / `SQL Server 2022` | Version-matched official behavior. Never use `.NET 11` docs to justify `.NET 10` behavior. |

---

## Section 5 — Program Lifecycle and Sequential Phases

| Stage | Name | Primary Objective & Deliverable | Mandatory Exit Criteria |
|---|---|---|---|
| **Stage 0** | **Governance Establishment** | Establish charter, policies, phase structure, ownership, tracking, and evidence rules (`SECURITY-ASSURANCE-PROGRAM.md`). | Governance doc reviewed; Engineering Methodology v1.1 reconciled; ASVS L2 target recorded; phase structure & status recorded; **Product Owner approval obtained**. |
| **Stage 1** | **Baseline Integrity & ASVS Mapping Audit** (`ASVS-MAP-QUALITY-01`) | Verify official ASVS 5.0.0 CSV provenance, audit every requirement in `ASVS-5.0-Security-Requirements-Matrix.md` against actual `src/`/`tests/`, separate applicability from verification, remove weak/generic mappings, and recalculate counts. *No broad remediation before baseline is trustworthy (except critical containment).* | Applicable L1/L2 inventory reviewed; Conditional & N/A decisions justified; false mappings corrected; counts independently verified; high-risk unverified items flagged; independent review complete. |
| **Stage 2** | **Risk Assessment & Architecture Decisions** | Reconcile [Threat-Model.md](./Threat-Model.md) and [Security-Gap-Register.md](./Security-Gap-Register.md); perform root-cause analysis; produce ADRs for material decisions; finalize dependency-aware remediation sequence. | Every major finding has owner & priority; ADRs have evidence & rejected alternatives; sequence, dependencies, and rollback requirements approved. *(Stage 3 PoCs, Stage 4 hosting/BIA/infra, and Stage 5 legal/security sign-off are downstream gates, not Stage 2 exit blockers).* |
| **Stage 3** | **Security Remediation Waves** | Execute approved fixes one bounded Work Package at a time using `RED → GREEN → REFACTOR` and SQL Server tests. *Reconciled Wave Queue:* **Wave 1:** `SEC-CODE-07` (`Active`) → `SEC-CODE-06-T` → `SEC-CODE-02-T` → `SEC-SUPPLY-02` *(subject to required independent approval)*; **Wave 2:** `SEC-CODE-03` → `SEC-CODE-05-R` → `SEC-CODE-01`; **Wave 3:** `GAP-015` → `GAP-018` → `GAP-004` → `GAP-009` → `GAP-011` → `GAP-006` *(when React SPA is built)*. | Implementations complete; tests pass on SQL Server; independent review complete; evidence updated; remaining risks documented; no scope creep. |
| **Stage 4** | **Production Security Readiness** | Verify TLS, SQL cert validation, SQL Least Privilege, TDE, backup/restore drills, Data Protection cert/rotation/recovery, SMTP, MFA enforcement & recovery, distributed rate limiting, secret management, supply chain, OTLP/SIEM, incident response, environment separation, and load/performance. | All mandatory production gates have evidence from a production-representative environment; any exception has explicit Owner risk acceptance. |
| **Stage 5** | **Independent Security Verification & Sign-Off** | Re-evaluate all applicable L1/L2 requirements, re-test failures, verify production evidence, and produce final assessment (`Verified against L1/L2` / `Partially Verified` / `Not Ready for Production` / `Ready with Accepted Exceptions`). | Verification report & traceability complete; remaining risks recorded; independent review complete; **Product Owner sign-off recorded**. |
| **Stage 6** | **Continuous Security Maintenance** | Ongoing dependency scanning, architecture/PR security review, incident/audit monitoring, periodic threat-model & control review, and governed ASVS version upgrades (no silent standard migration). | Continuous evidence freshness maintained; new changes assessed against baseline. |

---

## Section 6 — Work Package Management

Every security Work Package must have a unique, non-reusable identifier and use the following standard template:

- **Work Package ID / Title / Objective**
- **ASVS Requirements Addressed** (exact `v5.0.0-*` IDs)
- **Business and Technical Risk**
- **Current Implementation State & Root Cause**
- **Scope & Explicit Non-Goals**
- **Prerequisites & Dependencies**
- **Official Sources & Architecture Decisions (ADRs)**
- **Proposed Implementation & Migration Impact**
- **TDD Strategy (`RED → GREEN → REFACTOR`) & Test Scenarios**
- **Expected Evidence & Acceptance Criteria**
- **Rollback Strategy**
- **Independent Review Requirements**
- **Owner Decisions Required**
- **Completion Report** (filled only upon closure)

---

## Section 7 — Progress and Traceability

### 7.1 Live Program Status
- **Date:** `2026-12-04`
- **Current Phase:** **Stage 3 — Security Remediation Waves (Wave 1 Merged; Wave 2 Controls `D-01`–`D-04` + `RetailFlow.Audit.Merchant` Implemented & Locally Tested on `feature/wp-b-supply-chain`)** *(Production Security Readiness: **`Not Ready for Production`**)*
- **Completed Phases:** **Stage 0 — Governance Establishment** (`966908f`)، **Stage 1 — Baseline Integrity** (`ASVS-MAP-QUALITY-01` + `R1` Independent Review `PASS`)، **Stage 2 — Risk Assessment & Architecture Decisions: Formally Closed** (`2026-12-04`, Product Owner Authorized — §5 analytical exit criteria closed).
- **Wave 1 & Wave 2 Implementation Status:** `SEC-CODE-07`, `SEC-CODE-06-T`, `SEC-CODE-02-T`, and `SEC-SUPPLY-02` merged into `main`; on `feature/wp-b-supply-chain` (`1a20b7a6d95e46837a7afdd270742c3213be1dcd`), Stage 2 controls (`D-01` `RedisAccountRateLimiter`, `D-02` `15..128` `Rune` + NFC + HIBP fail-closed, `D-03`/`D-04` `RequireConfirmedEmail=true` + non-enumerating `/auth/register`, and `RetailFlow.Audit.Merchant` in `MerchantEndpoints.cs`) are implemented and tested locally (except live multi-instance Redis execution).
- **Branch HEAD:** `feature/wp-b-supply-chain` @ `1a20b7a6d95e46837a7afdd270742c3213be1dcd`
- **Historical & Recent CI Runs:**
  - `8e026c4`: Run `47126900449` (`completed` / `success`)
  - `3261fa8`: Run `47129455248` (`completed` / `success`)
  - `966908f`: Run `47132321664` (`completed` / `success`)
  - `3de3480`: Run `47134616697` (`completed` / `success`)
  - `03125376`: Run `47137508723` (`completed` / `cancelled`)
  - `77f0e228`: Run `47139125859` (`completed` / `success`)
  - `153d1580`: Run `47221581083` (`completed` / `failure`)
  - `420b1f10`: Run `47227592411` (`completed` / `success` — Run Number `161`)
  - `e46d3025`: Supply Chain Run `47299129138` (`completed` / `success`)
  - `83aaaf0` (`PR #33`): CI Run `47301709848` (`completed` / `success`) & Supply Chain Run `47301709802` (`completed` / `success`)
- **Next Authorized Action:** استكمال التحقق من **WP-C** (مزامنة الوثائق) ثم البدء بـ **Wave 2** (`SEC-CODE-03` → `SEC-CODE-05-R` → `SEC-CODE-01`).

### 7.2 Canonical Document Map (No Duplication)
- **ASVS Requirement-Level Matrix:** [ASVS-5.0-Security-Requirements-Matrix.md](./ASVS-5.0-Security-Requirements-Matrix.md)
- **Security Architecture & Controls:** [Security-Architecture.md](./Security-Architecture.md) & [OWASP-Verification-Matrix.md](./OWASP-Verification-Matrix.md)
- **Threat Model:** [Threat-Model.md](./Threat-Model.md)
- **Security Gap Register:** [Security-Gap-Register.md](./Security-Gap-Register.md)
- **Security Test Matrix:** [Security-Test-Matrix.md](./Security-Test-Matrix.md)
- **Remediation Backlog:** [Security-Remediation-Backlog.md](./Security-Remediation-Backlog.md)
- **Security Sign-Off:** [Security-Sign-Off.md](./Security-Sign-Off.md)
- **Open Items & Product Gaps:** [Production-Gaps-and-Decision-Backlog.md](../10-open-items/Production-Gaps-and-Decision-Backlog.md)
- **Official Standards & References:** [Standards-and-References.md](../11-references/Standards-and-References.md)
- **ADRs:** [doc/02-architecture/adr/README.md](../02-architecture/adr/README.md)

---

## Section 8 — Change Control and Safety Rules

1. **No commits** without explicit Product Owner authorization.
2. **No pushes** without explicit authorization.
3. **No PR creation** without explicit authorization.
4. **No merge** without explicit authorization.
5. **No production deployment** without explicit authorization.
6. **No production database migration or mutation** during documentation-only tasks.
7. **No destructive test execution** against persistent or production data (`RetailFlowProduct` must never be mutated by tests).
8. **No branch switching or cleanup** (`git reset --hard`, `git clean`, `git checkout -- .`) that risks losing user work.
9. **No reverting** unrelated modifications.
10. **No unapproved architectural redesign.**
11. **No adding NuGet/npm packages** without explicit technical justification.
12. **No claiming a test passed** without actual execution evidence.
13. **No claiming CI success** without checking the terminal result and matching commit SHA.
14. **No treating previous test results** as evidence for a newer commit.
15. **No marking tasks complete** merely because documentation was written.

*Containment Rule:* If an assessment uncovers a critical vulnerability requiring immediate containment, report it immediately and propose the smallest safe action without executing unapproved production-impacting changes.

---

## Section 9 — Source and Evidence Quality Policy

Every significant security recommendation must state: (1) source, (2) exact version/date, (3) what it establishes, (4) how it applies to RetailFlow, and (5) assumptions or limitations.

**Mandatory Source Preference Order:**
1. Official security standards (`OWASP ASVS 5.0.0`, `NIST SP 800-63B-4`, `SP 800-57 Rev. 5`, `SP 800-218 v1.1`, `IETF RFCs`).
2. Official platform & framework documentation (`Microsoft Learn` for `.NET 10` / `ASP.NET Core 10` / `EF Core 10` / `SQL Server 2022`).
3. Official security guidance (`OWASP Cheat Sheet Series`, `OWASP WSTG v4.2`).
4. Peer-reviewed or established expert research.
5. Reputable engineering references.
6. Community material as supplementary context only.

Never cite a source merely for keyword overlap; evidence must directly support the exact security claim.


## Section 9 — Source Archive Reconciliation (2026-12-09)

The uploaded ZIP is the evidence baseline for this package update. It has no `.git` directory, so this reconciliation deliberately does not claim a commit SHA or GitHub CI status.

| Area | Current source evidence | Verification / remaining work |
|---|---|---|
| React/TypeScript | `web/` contains the current client source, package manifest and lockfile. | Re-map ASVS and run browser E2E/Axe against the actual Product Host; prove publish-to-`wwwroot` deployment behavior. |
| Detailed health diagnostics | `/health/ready/details` carries Platform identity-scope metadata and `PlatformAdmin` authorization; public readiness returns a coarse status. | Tests were added/updated but not executed in this environment. |
| HTTP conditional updates | Cart, customer/merchant order, category, product, inventory and delivery-zone mutations use shared `IfMatchHeaderParser` / `IfMatchPrecondition` semantics. | Run the full SQL Server integration suite; verify consumers send strong ETags. |
| Supply chain | Workflow source includes npm audit, Web CycloneDX SBOM, CodeQL C# and CodeQL JavaScript/TypeScript. | GitHub Actions execution and artifact/alert review are pending. |
| Production operations | Data Protection certificates, SQL least privilege/TLS/TDE/restore, Redis topology, SMTP, OTLP/SIEM, WAF/Proxy and load evidence are not supplied by the archive. | Complete deployment-specific evidence and sign-off; source-only review cannot close these gates. |

**Assurance decision:** the approved ASVS 5.0.0 Level 2 objective remains a target, not a certification or a completed verification assertion. Production security sign-off remains blocked until applicable tests, live infrastructure checks, and the updated ASVS requirement mapping are complete.
