# RetailFlow — Engineering Documentation

**Document set:** Project documentation index  
**Current repository HEAD:** `main` @ `2955cbdf550712100c9da11ce44564d204c786b0` *(PR #169 merged `2027-01-02` — `PORTAL-F02` concurrency tests; `RetailFlow CI #1447` `53276792610` `completed/success` (`8/8` SQL shards, `3/3` Playwright shards), `Security #892` `53276792611` `completed/success`; PR #169 head `63fc99f`: `CI #1446` `53211371854` `completed/success`, `Security #891` `53211371770` `completed/success`; local uncommitted `PORTAL-F03`/`PORTAL-F05` batch verified `2027-01-02`: `138/138` Domain Unit, `62/62` targeted 9-suite SQL Integration with `-- xUnit.ParallelizeTestCollections=false`; full CI/Playwright/Security on new changes pending PR)*
**Architecture source review baseline:** `main` @ `2955cbdf550712100c9da11ce44564d204c786b0` *(prior baselines `46d4c214`, `dcedfe40`, and `fbbd6245` retained as historical references)*
**Date:** 2027-01-02
**Status:** Current index; `ADR-018` (amended in D6–D12 by accepted `ADR-019`) **Accepted** by Project Owner on `2026-12-27`; `M0-OP4=CLOSED`; `ADR-024` **Merged (Pending Owner Formal Sign-Off — `OD-PORTAL-02` & `ADR-023` `OD-5` still pending)**. `Model C Stage 3=PROHIBITED`; `M0=HOLD`; `M1=BLOCKED`; `PRODUCTION_READINESS=BLOCKED`.
**Documents under `doc/`:** **271** tracked Markdown files verified via `git ls-files "doc/*.md" "doc/**/*.md"` on `main` @ `2955cbdf550712100c9da11ce44564d204c786b0`.

> **Phase 1.4 documentation alignment (`2026-12-28`, `main` @ `dcedfe40c5f0656a5e61fe27f29702c6c612fb42`):** The canonical target specification [ADR-018-Target-Domain-Model.md](./00-governance/ADR-018-Target-Domain-Model.md) (Section 5) now consolidates the validated Commerce Domain Specification v1 extensions with explicit `ACCEPTED ADR` / `RECOMMENDED — OWNER APPROVAL REQUIRED` / `ADR AMENDMENT REQUIRED` / `OPEN` / `DEFERRED` / `REJECTED` statuses. Merchant Dashboard and Platform Admin Dashboard remain frozen; Typography and Color Palette (`web/src/styles/base/tokens.css`) remain locked; any experimental storefront is not a domain constraint. `ADR-018`/`ADR-019` remain **Accepted**, `M0-OP4` remains **`CLOSED`**, and `M0 = HOLD`, `M1 = BLOCKED`, `PRODUCTION_READINESS = BLOCKED`.
>
> **Local dev DB baseline (`2026-12-29`):** Local `localhost/RetailFlowProduct` (`Ayhm` / `MSSQLSERVER`) was dropped, recreated cleanly (`create_date: 2026-12-29 15:58:48.917`), and migrated from scratch with **`56`** applied EF Core migrations (`0` pending model changes, `10/10` triggers enabled, reference rows only: `AspNetRoles=3`, `Currencies=8`, `0` tenant/experimental rows).

> **Important:** This branch updates documentation only. It does not alter Product Host source code, EF Core entities/configurations, migrations, SQL schema, production data, or deployment. The proposed Multi-Vertical Catalog model is not implemented in the current database. Test/CI/security/production evidence keeps its original commit and run scope.

> **Historical snapshot — superseded by governance acceptance on 2026-12-27 and Phase 1.4 alignment on 2026-12-28 (`2026-12-24`):** PR #131 is merged and its complete CI run passed. PR #132 is also merged; the latest `main` baseline is `f129f0b0fd90138ebac63e2f703b26cd486ec61d`. ADR-019 is Accepted as a partial amendment of ADR-018 Decisions 6–12; all surviving original ADR-018 decision clauses 1–5 and 13 have owner approval within their recorded scopes, while the complete ADR-018 document package remains Proposed pending final consistency review and separate formal acceptance; M0-OP4 remains `PENDING_FORMAL_PACKAGE_ACCEPTANCE`, M0 remains `HOLD`, M1 remains `BLOCKED`, and Production Readiness remains `BLOCKED`. Historical repository counts and evidence below retain their original scope unless explicitly revalidated.

## Start here

| Need | Start with |
|---|---|
| Understand the current product and implemented scope | [Product Overview](./01-product/Product-Overview.md) and [Implemented Capabilities](./01-product/Implemented-Capabilities-and-Scope.md) |
| Understand the current .NET architecture | [Architecture Overview](./02-architecture/Architecture-Overview.md), [Architecture Diagrams](./02-architecture/Architecture-Diagrams.md) |
| Review the multi-vertical reference study | [Commerce Reference Architecture Study](./02-architecture/Commerce-Reference-Architecture-Study.md) |
| Review the current proposed Model C design | [ADR-018 Target Domain Model](./00-governance/ADR-018-Target-Domain-Model.md), [Implementation & Migration Roadmap](./00-governance/ADR-018-Implementation-and-Migration-Roadmap.md), [accepted ADR-019](./02-architecture/adr/ADR-019-ADR-018-Model-C-Amendment.md), and [Post-ADR-019 M0-OP4 Review](./00-governance/ADR-018-Post-ADR019-Architecture-Review.md). The older [Target Data Model and ERD](./05-data/Target-Data-Model-and-ERD.md) and [Commerce Data Model Review](./05-data/Commerce-Data-Model-Review-and-Decision-Register.md) are historical/supporting research only where non-conflicting. |
| Review the architectural decision | [ADR-018](./02-architecture/adr/ADR-018-Multi-Vertical-Commerce-Core-and-Catalog.md), [ADR-019](./02-architecture/adr/ADR-019-ADR-018-Model-C-Amendment.md), and [Post-ADR-019 M0-OP4 Review](./00-governance/ADR-018-Post-ADR019-Architecture-Review.md) |
| Check the actual current schema | [Data Dictionary](./05-data/Data-Dictionary.md), [Database Architecture](./05-data/Database-Architecture.md), [EF Migrations](./05-data/EF-Migrations.md) |
| Check API routes and contracts | [API Reference](./04-api/API-Reference.md), [API Errors and Validation](./04-api/API-Errors-and-Validation.md) |
| Check security posture and open gates | [Security Index](./06-security/README.md), [Security Sign-Off](./06-security/Security-Sign-Off.md) |
| Check CI, tests and operations | [CI Pipeline](./07-quality/CI-Pipeline.md), [Testing Strategy](./07-quality/Testing-Strategy.md), [Deployment Runbook](./08-operations/Deployment-Runbook.md) |
| Operational engineering methodology & Rules/Skills inventory | [Engineering Methodology v2.0](../RetailFlow_Engineering_Methodology.md) (2026-12-23) and [v2.1 Delta](./00-governance/Engineering-Methodology-v2.1-Delta.md) (operational reference only; does **not** override `AGENTS.md` or `.agents/rules/*`) |
| Find any documentation file | [Documentation Inventory and Synchronization](./00-governance/Documentation-Inventory-and-Synchronization.md) |

## Current repository facts

| Fact | Current source baseline |
|---|---|
| Runtime | .NET 10 / ASP.NET Core 10 |
| Persistence | EF Core 10 / SQL Server |
| Product Host | Layered .NET Host: API, Application, Domain, Infrastructure |
| Frontend | React 19 / TypeScript / Vite, same-origin SPA |
| Persistence model | 42 `DbSet<T>` declarations (40 public, 2 internal) |
| EF Core migrations | 53 Product Host migration classes |
| Fluent configurations | 30 files |
| Current tenant boundary | Store-scoped data using StoreId |
| StoreType | Physical / OnlineOnly (not a commerce vertical) |
| Catalog | Product with one required primary CategoryId, text ProductSpecifications, optional variants |
| Inventory | InventoryItem with OnHand / Reserved, no location dimension |
| Production readiness | Not yet Production-Verified; security sign-off remains Not Ready |

## How to interpret this documentation

1. **Living references** describe the current source at the stated SHA. **Current repository HEAD** is `main` @ `2955cbdf550712100c9da11ce44564d204c786b0`; **local working-tree additions** (`2027-01-02`) cover `PORTAL-F03` (`MerchantAccountInvitationService`), `PORTAL-F05` (`PlatformMerchantAccountService`), and documentation reconciliation (`CI` on the new commit remains pending until push/PR). Live production database state remains **Unverified**.
2. **ADRs** preserve the decision as recorded, including whether it is Accepted, Proposed, or historical. A proposed ADR is not an implementation claim.
3. **Work packages and audits** preserve their original branch, SHA, dates, and test/CI run IDs. A new documentation date does not rerun their tests.
4. **Historical evidence** is retained for auditability. It must not be silently rewritten to appear current.
5. **Target architecture** describes intended future design only. The proposed Vertical, Attribute Template, controlled Option Value, Variant Media and pricing extensions do not exist in the current DB schema.
6. **No production-readiness inference:** a workflow file, deployment manifest or local test does not prove that production infrastructure was provisioned or verified.

See [Documentation Standard](./00-governance/Documentation-Standard.md), [Repository Baseline](./00-governance/Repository-Baseline.md), and the complete [Documentation Inventory](./00-governance/Documentation-Inventory-and-Synchronization.md).

## Complete documentation tree

The tree below is regenerated from the Git tree for this documentation branch.

```text
├── 00-governance
│   ├── ADR-018-Final-Review-Addendum.md
│   ├── ADR-018-Implementation-and-Migration-Roadmap.md
│   ├── ADR-018-Independent-Architecture-Research.md
│   ├── ADR-018-Options-and-Decision-Matrix.md
│   ├── ADR-018-Owner-Decision-Proposal.md
│   ├── ADR-018-Post-ADR019-Architecture-Review.md
│   ├── ADR-018-Target-Domain-Model.md
│   ├── ADR-018-Tenant-Isolation-and-Security-Assessment.md
│   ├── Documentation-Inventory-and-Synchronization.md
│   ├── Documentation-Standard.md
│   ├── Engineering-Methodology-v2.1-Delta.md
│   ├── M0.2.3-Independent-Code-Review.md
│   ├── M0.3-Engineering-Design-and-Verification.md
│   ├── M0.3-Final-Independent-Verification-Report.md
│   ├── M0.3-SQL-Integration-Execution-Report.md
│   ├── M0.4-Phase-A-Final-Findings-Report.md
│   ├── M0.4-Phase-A-ReadOnly-Physical-Audit-Report.md
│   ├── M0.4-Phase-A-Runtime-Failure-Incident-Note.md
│   ├── M0.4-Physical-Database-Audit-Report.md
│   ├── M0.4-Principal-Security-Review.md
│   ├── M0.4-Provisioning-Verification-Report.md
│   ├── M0.4-ReadOnly-Principal-Provisioning-Plan.md
│   ├── M0.4-Remediation-Backlog.md
│   ├── M0.4-SQLServer-Certificate-Validation-Report.md
│   ├── M0.4-Target-Database-Readiness-Report.md
│   ├── M0.4-Target-Database-Verification-Report.md
│   ├── M0.5-A2-Backup-Destination-Assessment.md
│   ├── M0.5-A2-Final-Backup-Command-Final-DRAFT.md
│   ├── M0.5-A2-Final-Backup-Destination-Assurance.md
│   ├── M0.5-A2-Final-Log-Backup-Authorization.md
│   ├── M0.5-A2-Final-Log-Backup-Command-Review.md
│   ├── M0.5-A2-Final-Log-Backup-Execution-Report.md
│   ├── M0.5-A2-Final-Log-Backup-Owner-Approval.md
│   ├── M0.5-A2-Final-Log-Backup-Proposal.md
│   ├── M0.5-A2-Final-Log-Backup-Verification-Results.md
│   ├── M0.5-A2-Owner-Execution-Authorization.md
│   ├── M0.5-A2-Post-SIMPLE-Full-Backup-Authorization-Request.md
│   ├── M0.5-A2-Post-SIMPLE-Full-Backup-Strategy.md
│   ├── M0.5-A2-Pre-Switch-Backup-Gate.md
│   ├── M0.5-A2-Pre-Switch-Current-State-Report.md
│   ├── M0.5-A2-Recovery-Model-Impact-Assessment.md
│   ├── M0.5-A2-Return-to-FULL-Plan.md
│   ├── M0.5-A2-Separate-Recovery-Model-Change-Authorization.md
│   ├── M0.5-A2-SIMPLE-Execution-Runbook-DRAFT.md
│   ├── M0.5-A2-SIMPLE-Post-Transition-Verification.md
│   ├── M0.5-A2-SIMPLE-Recovery-Model-Execution-Plan.md
│   ├── M0.5-A2-SIMPLE-Transition-Evidence-Review.md
│   ├── M0.5-A2-SIMPLE-Transition-Execution-Report.md
│   ├── M0.5-A2-SIMPLE-Transition-Owner-Authorization.md
│   ├── M0.5-Actual-Backup-Chain-Assessment.md
│   ├── M0.5-Backup-Chain-Inventory.md
│   ├── M0.5-Backup-Evidence-Acquisition-Report.md
│   ├── M0.5-Backup-Storage-Evidence-Request-Email.md
│   ├── M0.5-DataProtection-Certificate-Escrow-Assessment.md
│   ├── M0.5-DataProtection-Local-Recovery-Architecture.md
│   ├── M0.5-DataProtection-Owner-Decision.md
│   ├── M0.5-DataProtection-Recovery-Plan.md
│   ├── M0.5-DataProtection-Recovery-Verification-Report.md
│   ├── M0.5-DBA-Evidence-Request-Email.md
│   ├── M0.5-Evidence-Submission-Guide.md
│   ├── M0.5-Execution-Preflight-Checklist.md
│   ├── M0.5-External-Backup-Dependencies.md
│   ├── M0.5-Final-Closure-Decision-Record.md
│   ├── M0.5-Final-Technical-Evidence-Addendum.md
│   ├── M0.5-Infrastructure-Security-Evidence-Request-Email.md
│   ├── M0.5-Local-Backup-Strategy.md
│   ├── M0.5-Local-Risk-Acceptance-Decision.md
│   ├── M0.5-Local-vs-Production-Readiness-Matrix.md
│   ├── M0.5-Operational-Backup-Restore-Drill-Plan.md
│   ├── M0.5-Owner-Closure-Checklist.md
│   ├── M0.5-Owner-Decision-Acceptance-Record.md
│   ├── M0.5-Owner-Decision-Analysis.md
│   ├── M0.5-Owner-Decision-Record.md
│   ├── M0.5-Owner-Decision-Worksheet.md
│   ├── M0.5-Owner-Dependency-Gate-Assessment.md
│   ├── M0.5-Owner-Evidence-Request-Package.md
│   ├── M0.5-Owner-Evidence-Validation-Report.md
│   ├── M0.5-Phase-2-Access-and-Owner-Action-Register.md
│   ├── M0.5-Phase-2-Backup-Media-Verification-Report.md
│   ├── M0.5-Phase-2-DataProtection-Recovery-Assessment.md
│   ├── M0.5-Phase-2-Owner-Dependency-Closure.md
│   ├── M0.5-Phase-2-Reconciliation-Report.md
│   ├── M0.5-Post-SIMPLE-Full-Backup-Execution-Report.md
│   ├── M0.5-Post-SIMPLE-Full-Backup-Owner-Authorization.md
│   ├── M0.5-Post-SIMPLE-Full-Backup-Proposal.md
│   ├── M0.5-Post-SIMPLE-Full-Backup-Verification.md
│   ├── M0.5-Readiness-Assessment-Report.md
│   ├── M0.5-Recovery-Model-Decision-Analysis.md
│   ├── M0.5-Recovery-Model-Owner-Recommendation.md
│   ├── M0.5-Remaining-Production-Gaps.md
│   ├── M0.5-Restore-Drill-Authorization-Preflight.md
│   ├── M0.5-Restore-Drill-Authorization-Template.md
│   ├── M0.5-Restore-Drill-Execution-Report.md
│   ├── M0.5-Restore-Drill-Validation-Results.md
│   ├── M0.5-Restore-Execution-Runbook-DRAFT.md
│   ├── M0.5-RPO-RTO-Decision-Proposal.md
│   ├── M0.5-RPO-RTO-Owner-Decision-Record.md
│   ├── M0.5-Single-Operator-Execution-Roadmap.md
│   ├── M0.5-Single-Operator-Governance-Model.md
│   ├── M0.5-SQL-Execution-Identity-Reconciliation.md
│   ├── M0.5-Stakeholder-Outreach-Plan.md
│   ├── M0.5-System-Owner-Decision-Request-Email.md
│   ├── M0.6-M0-OP3-RPO-RTO-Decision-Analysis.md
│   ├── M0.6-M0-OP4-ADR-018-Decision-Review.md
│   ├── M0.6-Owner-Governance-Decision-Record.md
│   ├── M0-OP4-Final-Acceptance-Readiness.md
│   ├── M0-OP4-Formal-Package-Acceptance-Readiness.md
│   ├── M0-Risk-Register.md
│   ├── Repository-Baseline.md
│   └── RF-19-M0.5-M0.6-Reconciliation-and-M1-Entry-Readiness.md
├── 01-product
│   ├── merchant-dashboard-discovery
│   │   ├── ADR-MD-07-Product-Variants.md
│   │   ├── Merchant-Dashboard-API-and-Data-Traceability.md
│   │   ├── Merchant-Dashboard-Complete-Page-Inventory.md
│   │   ├── Merchant-Dashboard-Current-State-Executive-Summary.md
│   │   ├── Merchant-Dashboard-Current-State-Master-Inventory.md
│   │   ├── Merchant-Dashboard-Data-Integrity-and-Functional-Audit.md
│   │   ├── Merchant-Dashboard-Feature-Status-Matrix.md
│   │   ├── Merchant-Dashboard-Full-Audit-and-Recovery-Plan.md
│   │   ├── Merchant-Dashboard-Operational-Monitoring-Audit.md
│   │   ├── Merchant-Dashboard-Overview-Implementation.md
│   │   ├── Merchant-Dashboard-Overview-Independent-Verification.md
│   │   ├── Merchant-Dashboard-Owner-Decisions.md
│   │   ├── Merchant-Dashboard-Product-Scope-and-Requirements-Baseline.md
│   │   ├── Merchant-Dashboard-UX-and-Responsiveness-Audit.md
│   │   ├── RetailFlow-Merchant-Dashboard-Final-Engineering-Audit.md
│   │   ├── WP-MD-00-Baseline-CI-and-9-Route-Release-Gate.md
│   │   ├── WP-MD-02-Orders-Products-Filters.md
│   │   ├── WP-MD-03-Inventory-Movement-History.md
│   │   ├── WP-MD-04-Customers-Directory.md
│   │   ├── WP-MD-05-Catalog-Management.md
│   │   ├── WP-MD-06-Order-Management-and-Fulfillment.md
│   │   ├── WP-MD-07-Product-Variants-and-Advanced-Catalog.md
│   │   ├── WP-MD-09-Workspace-UX-Accessibility-and-Responsive-Foundation.md
│   │   ├── WP-MD-10-Orders-Workbench-Completion.md
│   │   ├── WP-MD-11-Persistent-Notification-Center.md
│   │   ├── WP-MD-12-Operational-Reports-Center.md
│   │   └── WP-MD-13-Catalog-Productivity.md
│   ├── Implemented-Capabilities-and-Scope.md
│   └── Product-Overview.md
├── 02-architecture
│   ├── adr
│   │   ├── ADR-001-Layered-Product-Host.md
│   │   ├── ADR-002-SQL-Server-and-EF-Core.md
│   │   ├── ADR-003-Store-Scoped-Tenancy.md
│   │   ├── ADR-004-Cookie-Authentication-and-Server-Side-Tickets.md
│   │   ├── ADR-005-Checkout-Idempotency-and-Inventory-Reservation.md
│   │   ├── ADR-006-ASP.NET-Core-Identity-Adoption.md
│   │   ├── ADR-007-Commercial-MVP-Same-Origin-React-and-COD.md
│   │   ├── ADR-008-SQL-Backed-Email-Cooldown-and-Atomic-Reservation.md
│   │   ├── ADR-009-Durable-SQL-Email-Outbox.md
│   │   ├── ADR-010-Brevo-Transactional-Email-Provider.md
│   │   ├── ADR-011-Electronics-Storefront-Template.md
│   │   ├── ADR-012-API-Versioning-and-OpenAPI-Contract-Gate.md
│   │   ├── ADR-013-Per-Item-Stock-Count-Lock-and-Observation.md
│   │   ├── ADR-014-Permanent-Completed-Checkout-Idempotency.md
│   │   ├── ADR-015-Same-Origin-SPA-Custom-Header-CSRF-Amendment.md
│   │   ├── ADR-016-Brevo-Transactional-Email-and-Suppression-Webhook.md
│   │   ├── ADR-017-HIBP-Circuit-Breaker.md
│   │   ├── ADR-018-Multi-Vertical-Commerce-Core-and-Catalog.md
│   │   ├── ADR-019-ADR-018-Model-C-Amendment.md
│   │   ├── ADR-020-Equal-Store-Ownership-Model.md
│   │   ├── ADR-021-Merchant-Ownership-Lifecycle-and-Suspension-Policy.md
│   │   ├── ADR-FE-001-React-Boundary-and-Same-Origin-Hosting.md
│   │   ├── ADR-FE-002-API-Contract-Ownership-and-Type-Generation.md
│   │   ├── ADR-FE-003-Browser-Session-and-CSRF-Integration.md
│   │   ├── ADR-FE-004-Tenant-Context-and-Client-Cache-Isolation.md
│   │   ├── ADR-FE-005-Routing-Error-Handling-and-SPA-Host-Contract.md
│   │   ├── ADR-FE-006-Frontend-CI-and-Quality-Gates.md
│   │   ├── ADR-TEMPLATE.md
│   │   └── README.md
│   ├── Architecture-Diagrams.md
│   ├── Architecture-Overview.md
│   ├── Commerce-Reference-Architecture-Study.md
│   ├── Frontend-Accessibility-UX-and-Performance-Standards.md
│   ├── Frontend-Design-System.md
│   ├── Frontend-Foundation-Architecture.md
│   ├── Frontend-Hosting-and-Routing-Contract.md
│   ├── Frontend-Localization-and-Formatting-Standards.md
│   ├── Frontend-Modernization-Plan.md
│   ├── Frontend-Tenant-Cache-Strategy.md
│   ├── Runtime-Pipeline-and-Request-Flow.md
│   ├── WP-00-Frontend-Deep-Audit.md
│   ├── WP-FE-01B-Implementation-Readiness.md
│   └── WP-HOST-01-React-Production-Hosting-Integration.md
├── 03-domain
│   ├── Commerce-Lifecycle.md
│   └── Domain-Model.md
├── 04-api
│   ├── API-Errors-and-Validation.md
│   ├── API-Reference.md
│   ├── Frontend-API-Contract-Strategy.md
│   ├── Platform-Admin-and-Merchant-Invitations.md
│   └── Public-Order-Tracking.md
├── 05-data
│   ├── Commerce-Data-Model-Review-and-Decision-Register.md
│   ├── Database-Architecture.md
│   ├── Data-Dictionary.md
│   ├── EF-Migrations.md
│   ├── Phase-7.1-Implementation-Readiness-Reviewed.md
│   ├── Phase-7.1-WP-00-Implementation-Prompt-Reviewed-v2.md
│   ├── Relationship-Integrity-Audit.md
│   ├── RetailFlow_Consolidated_Engineering_Execution_Pack_v1.0.md
│   ├── Target-Data-Model-and-ERD.md
│   ├── Tenant-Integrity-Phase-1-Remediation.md
│   ├── Tenant-Integrity-Phase-2-Return-Concurrency.md
│   ├── Tenant-Integrity-Phase-3-COD-Ledger-Append-Only.md
│   └── WP-05-Architecture-Decision-Addendum.md
├── 06-security
│   ├── ASVS-5.0-Security-Requirements-Matrix.md
│   ├── ASVS-MAP-QUALITY-01-R1-Independent-Review.md
│   ├── ASVS-MAP-QUALITY-01-Report.md
│   ├── Equal-Ownership-Architecture-Audit.md
│   ├── Equal-Ownership-Authorization-Matrix.md
│   ├── Equal-Ownership-Evidence-Revalidation.md
│   ├── Equal-Ownership-Governance-Decisions.md
│   ├── Equal-Ownership-Implementation-Closure.md
│   ├── Equal-Ownership-Security-and-Tenant-Isolation.md
│   ├── Frontend-Session-and-CSRF-Integration.md
│   ├── Merchant-MFA-End-to-End-Implementation.md
│   ├── OWASP-Verification-Matrix.md
│   ├── README.md
│   ├── RF-18-Independent-Review-and-Live-E2E-Hardening.md
│   ├── RF-STORE-OWNERSHIP-08-Implementation-Report.md
│   ├── RF-STORE-OWNERSHIP-09-Independent-Verification-and-Closure.md
│   ├── RF-STORE-OWNERSHIP-10-If-Match-Consistency-Verification.md
│   ├── RF-STORE-OWNERSHIP-11-Implementation-and-Security-Verification.md
│   ├── RF-STORE-OWNERSHIP-13-Independent-Pre-Commit-Review.md
│   ├── RF-STORE-OWNERSHIP-E2E-Closure-Post-RF16.md
│   ├── SEC-BACKUP-01-Implementation-Record-2026-12-20.md
│   ├── SEC-CODE-03-Rate-Limiting-Architecture-Decision.md
│   ├── SEC-SUPPLY-01-Supply-Chain-Security-Assessment.md
│   ├── Security-Architecture.md
│   ├── Security-Assessment-and-Remediation-Plan.md
│   ├── SECURITY-ASSURANCE-PROGRAM.md
│   ├── Security-Gap-Register.md
│   ├── Security-Hardening-Execution-2026-12-18.md
│   ├── Security-Implementation-Update-2026-12-09.md
│   ├── Security-Remediation-Backlog.md
│   ├── Security-Sign-Off.md
│   ├── Security-Test-Matrix.md
│   ├── Stage-2-Owner-Decisions.md
│   ├── Stage-2-Risk-Assessment-and-Architecture-Decisions.md
│   ├── Threat-Model.md
│   ├── WP-SEC-01-Pre-Authentication-MFA-CSRF-Remediation.md
│   └── WP-SEC-02-MFA-Session-Assurance-Remediation.md
├── 07-quality
│   ├── CI-Pipeline.md
│   ├── Frontend-CI-Quality-Gates.md
│   └── Testing-Strategy.md
├── 08-operations
│   ├── Backup-and-Restore-Runbook.md
│   ├── Brevo-Transactional-Email-Setup.md
│   ├── Configuration-Reference.md
│   ├── Deployment-Runbook.md
│   ├── Health-and-Operations.md
│   ├── Incident-Response-Runbook.md
│   ├── Local-Development.md
│   ├── Performance-Engineering-Workstream.md
│   ├── Production-HTTPS-Deployment-Guide.md
│   ├── Resilience-and-Observability.md
│   ├── Wave3-Production-Readiness-Runbooks.md
│   └── Windows-PowerShell-51-Cancellation-Root-Cause-and-Remediation.md
├── 09-traceability
│   ├── Feature-Code-Test-Matrix.md
│   └── Frontend-Standards-Traceability-Matrix.md
├── 10-open-items
│   └── Production-Gaps-and-Decision-Backlog.md
├── 11-references
│   ├── Frontend-Official-Documentation-Register.md
│   ├── Security-Standards-and-Practitioner-References.md
│   └── Standards-and-References.md
├── frontend-ui-contract.md
└── README.md
```

## Historical execution records

The following dated updates are retained as historical evidence. Their CI and validation claims remain scoped to the source commits and runs recorded at the time; they are not assertions about the current baseline.

## تحديث 2026-12-13 — Same-Origin Production Hosting (`WP-HOST-01` — `Verified`)

تم تنفيذ حزمة `WP-HOST-01` على فرع `feature/wp-host-01-react-publish-artifact` (PR `#46`) بعد دمج `main` (`b99b7f96c2f09b0fa2fd86bdf20185de28d27862`). التحقق المحلي بعد المزامنة نجح على Windows PowerShell `5.1.29683.1000` (`Test-PublishProduct.ps1` `9/9`، `publish-product.ps1` `60` ملف واجهة / `130` ملف نشر، و`PublishedArtifactIntegrationTests` `1/1` على LocalDB، وفحص Playwright ضد الـ publish output). كما نجح Push CI Run `49120550361` وPR CI Run `49120553963` على `b15fa46db6898122cc3c7f97a42ddf466245e01e`، بما فيها SQL Integration Shards الثلاثة وFrontend Quality Gates وWindows PowerShell 5.1 وPublish Artifact verification. تم رفع artifact بحجم أرشيف `30,965,965` bytes وSHA-256 `bdb9021ec75185b15dc33600e486390f1ed02ffa4fff71e707208d0d99f0487f`. وظيفة Frontend Browser E2E & Axe-Core كانت `Skipped` بشرط التفعيل، بينما نجح Playwright smoke المحلي. لا يشمل ذلك نشر Production أو اعتماد Gate E.

القرار يثبت فصل مصدر React عن ملفات الإنتاج، ويحدد تجميع `web/dist` داخل `wwwroot` في مجلد النشر `artifacts/publish/RetailFlow.Api/`، مع الإبقاء على `UseStaticFiles` في هذه المرحلة. لا يتضمن توسيع CSP أو تغيير API أو Authentication/CSRF أو قاعدة البيانات أو نشر التطبيق.

**حدود دليل CI:** التشغيل `49094358173` دليل تاريخي على فرع `feature/nexacore-storefront-catalog` فقط. أما إثبات WP-HOST-01 الحالي فهو Push Run `49120550361` وPR Run `49120553963` على commit `b15fa46db6898122cc3c7f97a42ddf466245e01e`.

## تحديث 2026-12-09

ابدأ من [`06-security/Security-Implementation-Update-2026-12-09.md`](./06-security/Security-Implementation-Update-2026-12-09.md) لقراءة التغييرات الأمنية الفعلية التي أُدخلت على المصدر، واختبارات الانحدار المضافة، والقيود التي ما زالت تحتاج بيئة Production أو تشغيل CI. لا تعتبر الحالات القديمة في الملفات التاريخية دليلاً على اكتمال الإصلاحات الجديدة.

## قواعد الحالة

- **Implemented:** يوجد تنفيذ في Product Host الأساسي `src/`، ويُشار إلى موضع الدليل.
- **Tested:** يوجد اختبار في `tests/` أو CI ينفّذ الاختبار؛ هذا لا يعني أن جميع ظروف الإنتاج قد اختُبرت.
- **Partially implemented:** التنفيذ موجود لكن هناك اعتماد أو سلوك مهم غير مكتمل/غير موصول.
- **Experimental:** الكود موجود تحت `experiments/` ولا يُعامل كجزء من Product Host.
- **Not found:** لم يظهر تنفيذ في الشجرة المفحوصة. لا يعني ذلك استحالة وجوده خارج هذا المستودع.
- **Open decision:** لا يكفي الكود لتحديد قرار المنتج أو التشغيل بصورة موثوقة.

## حدود الاعتماد

هذه النسخة Baseline توثيقية أولى. هي ليست Product Requirements Specification معتمدة من أصحاب المصلحة، ولا إثبات امتثال OWASP، ولا تقرير Penetration Test، ولا إثبات جاهزية Production. يجب مراجعة البنود المفتوحة في `10-open-items` وإقرارها قبل تحويل الوثائق إلى Baseline معتمد.

## تحديث 2026-12-18 — Frontend Engineering Modernization

تمت إعادة قراءة الواجهة الفعلية على `main` @ `b219b3da5294e64010a5dc8ea5e889f9aecef8aa`، وتسجيل خط الأساس وخطة العمل في [Frontend-Modernization-Plan.md](./02-architecture/Frontend-Modernization-Plan.md). أول شريحة تنفيذية تقوّي التحقق من وجهات API والتنقل بعد تطبيع URL، دون تغيير عقد الجلسة أو CSRF أو تصميم الواجهة. التغييرات على فرع `feature/frontend-url-boundary-hardening`؛ لا دمج أو نشر ضمن هذه الحزمة.

## تحديث 2026-12-19 — تدقيق الأمان وتشديد حدود مسارات MFA والدعوات

بناءً على التدقيق الأمني الشامل على `main` @ `b8157c18579f682ca430f66e76ffbc5b9b8bac51` (فرع الإصلاح `feature/security-mfa-ratelimit-sync`)، تم توسيع `IsSensitiveAuthPath` في `src/RetailFlow.Api/Hosting/ProductHostExtensions.cs` ليشمل `/auth/mfa/` و`/auth/accept-invitation` ضمن `AuthPermitLimit` في `GlobalLimiter` (استناداً إلى OWASP Multifactor Authentication Cheat Sheet وتوثيق ASP.NET Core `PartitionedRateLimiter`)، مع إضافة اختبار انحدار في `tests/RetailFlow.Api.IntegrationTests/SecurityHardeningVerificationTests.cs`. تبقى بوابات الإنتاج التشغيلية (Redis المُدار، شهادات Data Protection وTLS، SIEM/OTLP، حماية فرع `main`، واختبارات الحمل `k6`) مفتوحة حتى التزويد الفعلي.
