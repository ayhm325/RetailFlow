# Documentation Inventory and Synchronization Register

**Status:** Repository-wide inventory and synchronization record  
**Date:** 2026-12-22  
**Current code baseline:** `main` @ `ce338fb0049fae4b23415cc2e7b98248319735b8`  
**Documentation branch:** `docs/reference-architecture-target-erd`  
**Related PR:** [#110 — docs: review multi-vertical commerce data model and target ERD](https://github.com/ayhm325/RetailFlow/pull/110)

## 1. Inventory result

The inventory below was generated from the Git tree at the documentation branch head, not from a manually maintained list.

| Measure | Count |
|---|---:|
| Markdown documents under `doc/` on this branch | 136 |
| Existing Markdown documents under `doc/` on current `main` | 131 |
| New target-architecture/design documents in this branch | 4 |
| Main repository tracked files (current source baseline) | 1,091 |
| Main repository Markdown files (all directories) | 176 |
| Product Host `DbSet<T>` declarations | 41 |
| Product Host EF Core migration classes | 49 |
| EF migration designer files | 48 |
| `RetailFlowDbContextModelSnapshot` files | 1 |

The four new target-design documents are:
- `doc/02-architecture/Commerce-Reference-Architecture-Study.md`
- `doc/02-architecture/adr/ADR-018-Multi-Vertical-Commerce-Core-and-Catalog.md`
- `doc/05-data/Target-Data-Model-and-ERD.md`
- `doc/05-data/Commerce-Data-Model-Review-and-Decision-Register.md`

The fifth new document is this inventory itself: `doc/00-governance/Documentation-Inventory-and-Synchronization.md`.

## 2. How to read document status

| Classification | Meaning | Required handling |
|---|---|---|
| Living reference | Describes current source, API, data model, operational configuration, quality or traceability | Update when implementation changes; pin to a full source SHA; state evidence scope. |
| Architecture decision record | Records accepted, proposed, superseded or historical engineering decisions | Preserve decision history. Do not rewrite an old ADR to make it appear that a newer decision existed earlier. |
| Proposed target architecture | Describes an approved product direction or proposed technical model not yet implemented | Must say `Proposed`; never list proposed entities as current schema or capabilities. |
| Work package / audit / execution record | Records a plan, historical review, CI run, independent audit or implementation task | Preserve original commit/run/date. Add reconciliation notes if later evidence changes current interpretation. |
| Security and compliance evidence | ASVS, OWASP, threat model, security review, remediation or sign-off | Never infer current verification from an old status table; retain run IDs and exact SHAs. |
| External reference | Official documentation, standard, framework or project reference | Identify edition/version and distinguish normative source text from RetailFlow interpretation. |

## 3. Synchronization policy

1. **Source baseline:** current source facts in this branch are reconciled to `main` @ `ce338fb0049fae4b23415cc2e7b98248319735b8`.
2. **Historical evidence:** test totals, CI results, security findings, phase reports, and deployment evidence retain their own original commit and run IDs. Updating a document today does not re-run those checks.
3. **Current vs target:** the existing schema remains 41 DbSet declarations and 49 Product Host migration classes. The proposed Multi-Vertical entities are not part of current SQL Server schema.
4. **No inferred production readiness:** a workflow definition or deployment manifest does not prove a successful run or live production provisioning.
5. **Change coupling:** changes to entities/configurations/migrations update Data Dictionary, Database Architecture, and EF Migrations; endpoint/DTO changes update API Reference and traceability; lifecycle/security/operations changes update the relevant specifications and sign-off gates.
6. **Review requirement:** all target schema changes remain behind M0 data inventory, backup/restore evidence, reviewed SQL scripts, and explicit owner approval.

## 4. Directory-level inventory

### `doc/00-governance` (3)

- `doc/00-governance/Documentation-Inventory-and-Synchronization.md` — Governance / index (this document)
- `doc/00-governance/Documentation-Standard.md` — Governance / index
- `doc/00-governance/Repository-Baseline.md` — Governance / index

### `doc/01-product` (29)

- `doc/01-product/Implemented-Capabilities-and-Scope.md` — Living reference or supporting specification
- `doc/01-product/Product-Overview.md` — Living reference or supporting specification
- `doc/01-product/merchant-dashboard-discovery/ADR-MD-07-Product-Variants.md` — Work package / audit / historical snapshot
- `doc/01-product/merchant-dashboard-discovery/Merchant-Dashboard-API-and-Data-Traceability.md` — Work package / audit / historical snapshot
- `doc/01-product/merchant-dashboard-discovery/Merchant-Dashboard-Complete-Page-Inventory.md` — Work package / audit / historical snapshot
- `doc/01-product/merchant-dashboard-discovery/Merchant-Dashboard-Current-State-Executive-Summary.md` — Work package / audit / historical snapshot
- `doc/01-product/merchant-dashboard-discovery/Merchant-Dashboard-Current-State-Master-Inventory.md` — Work package / audit / historical snapshot
- `doc/01-product/merchant-dashboard-discovery/Merchant-Dashboard-Data-Integrity-and-Functional-Audit.md` — Work package / audit / historical snapshot
- `doc/01-product/merchant-dashboard-discovery/Merchant-Dashboard-Feature-Status-Matrix.md` — Work package / audit / historical snapshot
- `doc/01-product/merchant-dashboard-discovery/Merchant-Dashboard-Full-Audit-and-Recovery-Plan.md` — Work package / audit / historical snapshot
- `doc/01-product/merchant-dashboard-discovery/Merchant-Dashboard-Operational-Monitoring-Audit.md` — Work package / audit / historical snapshot
- `doc/01-product/merchant-dashboard-discovery/Merchant-Dashboard-Overview-Implementation.md` — Work package / audit / historical snapshot
- `doc/01-product/merchant-dashboard-discovery/Merchant-Dashboard-Overview-Independent-Verification.md` — Work package / audit / historical snapshot
- `doc/01-product/merchant-dashboard-discovery/Merchant-Dashboard-Owner-Decisions.md` — Work package / audit / historical snapshot
- `doc/01-product/merchant-dashboard-discovery/Merchant-Dashboard-Product-Scope-and-Requirements-Baseline.md` — Work package / audit / historical snapshot
- `doc/01-product/merchant-dashboard-discovery/Merchant-Dashboard-UX-and-Responsiveness-Audit.md` — Work package / audit / historical snapshot
- `doc/01-product/merchant-dashboard-discovery/RetailFlow-Merchant-Dashboard-Final-Engineering-Audit.md` — Work package / audit / historical snapshot
- `doc/01-product/merchant-dashboard-discovery/WP-MD-00-Baseline-CI-and-9-Route-Release-Gate.md` — Work package / audit / historical snapshot
- `doc/01-product/merchant-dashboard-discovery/WP-MD-02-Orders-Products-Filters.md` — Work package / audit / historical snapshot
- `doc/01-product/merchant-dashboard-discovery/WP-MD-03-Inventory-Movement-History.md` — Work package / audit / historical snapshot
- `doc/01-product/merchant-dashboard-discovery/WP-MD-04-Customers-Directory.md` — Work package / audit / historical snapshot
- `doc/01-product/merchant-dashboard-discovery/WP-MD-05-Catalog-Management.md` — Work package / audit / historical snapshot
- `doc/01-product/merchant-dashboard-discovery/WP-MD-06-Order-Management-and-Fulfillment.md` — Work package / audit / historical snapshot
- `doc/01-product/merchant-dashboard-discovery/WP-MD-07-Product-Variants-and-Advanced-Catalog.md` — Work package / audit / historical snapshot
- `doc/01-product/merchant-dashboard-discovery/WP-MD-09-Workspace-UX-Accessibility-and-Responsive-Foundation.md` — Work package / audit / historical snapshot
- `doc/01-product/merchant-dashboard-discovery/WP-MD-10-Orders-Workbench-Completion.md` — Work package / audit / historical snapshot
- `doc/01-product/merchant-dashboard-discovery/WP-MD-11-Persistent-Notification-Center.md` — Work package / audit / historical snapshot
- `doc/01-product/merchant-dashboard-discovery/WP-MD-12-Operational-Reports-Center.md` — Work package / audit / historical snapshot
- `doc/01-product/merchant-dashboard-discovery/WP-MD-13-Catalog-Productivity.md` — Work package / audit / historical snapshot

### `doc/02-architecture` (40)

- `doc/02-architecture/Architecture-Diagrams.md` — Living reference or supporting specification
- `doc/02-architecture/Architecture-Overview.md` — Living reference or supporting specification
- `doc/02-architecture/Commerce-Reference-Architecture-Study.md` — Proposed target architecture
- `doc/02-architecture/Frontend-Accessibility-UX-and-Performance-Standards.md` — Living reference or supporting specification
- `doc/02-architecture/Frontend-Design-System.md` — Living reference or supporting specification
- `doc/02-architecture/Frontend-Foundation-Architecture.md` — Living reference or supporting specification
- `doc/02-architecture/Frontend-Hosting-and-Routing-Contract.md` — Living reference or supporting specification
- `doc/02-architecture/Frontend-Localization-and-Formatting-Standards.md` — Living reference or supporting specification
- `doc/02-architecture/Frontend-Modernization-Plan.md` — Living reference or supporting specification
- `doc/02-architecture/Frontend-Tenant-Cache-Strategy.md` — Living reference or supporting specification
- `doc/02-architecture/Runtime-Pipeline-and-Request-Flow.md` — Living reference or supporting specification
- `doc/02-architecture/WP-00-Frontend-Deep-Audit.md` — Work package / audit / historical snapshot
- `doc/02-architecture/WP-FE-01B-Implementation-Readiness.md` — Work package / audit / historical snapshot
- `doc/02-architecture/WP-HOST-01-React-Production-Hosting-Integration.md` — Work package / audit / historical snapshot
- `doc/02-architecture/adr/ADR-001-Layered-Product-Host.md` — Architecture decision record
- `doc/02-architecture/adr/ADR-002-SQL-Server-and-EF-Core.md` — Architecture decision record
- `doc/02-architecture/adr/ADR-003-Store-Scoped-Tenancy.md` — Architecture decision record
- `doc/02-architecture/adr/ADR-004-Cookie-Authentication-and-Server-Side-Tickets.md` — Architecture decision record
- `doc/02-architecture/adr/ADR-005-Checkout-Idempotency-and-Inventory-Reservation.md` — Architecture decision record
- `doc/02-architecture/adr/ADR-006-ASP.NET-Core-Identity-Adoption.md` — Architecture decision record
- `doc/02-architecture/adr/ADR-007-Commercial-MVP-Same-Origin-React-and-COD.md` — Architecture decision record
- `doc/02-architecture/adr/ADR-008-SQL-Backed-Email-Cooldown-and-Atomic-Reservation.md` — Architecture decision record
- `doc/02-architecture/adr/ADR-009-Durable-SQL-Email-Outbox.md` — Architecture decision record
- `doc/02-architecture/adr/ADR-010-Brevo-Transactional-Email-Provider.md` — Architecture decision record
- `doc/02-architecture/adr/ADR-011-Electronics-Storefront-Template.md` — Architecture decision record
- `doc/02-architecture/adr/ADR-012-API-Versioning-and-OpenAPI-Contract-Gate.md` — Architecture decision record
- `doc/02-architecture/adr/ADR-013-Per-Item-Stock-Count-Lock-and-Observation.md` — Architecture decision record
- `doc/02-architecture/adr/ADR-014-Permanent-Completed-Checkout-Idempotency.md` — Architecture decision record
- `doc/02-architecture/adr/ADR-015-Same-Origin-SPA-Custom-Header-CSRF-Amendment.md` — Architecture decision record
- `doc/02-architecture/adr/ADR-016-Brevo-Transactional-Email-and-Suppression-Webhook.md` — Architecture decision record
- `doc/02-architecture/adr/ADR-017-HIBP-Circuit-Breaker.md` — Architecture decision record
- `doc/02-architecture/adr/ADR-018-Multi-Vertical-Commerce-Core-and-Catalog.md` — Architecture decision record
- `doc/02-architecture/adr/ADR-FE-001-React-Boundary-and-Same-Origin-Hosting.md` — Architecture decision record
- `doc/02-architecture/adr/ADR-FE-002-API-Contract-Ownership-and-Type-Generation.md` — Architecture decision record
- `doc/02-architecture/adr/ADR-FE-003-Browser-Session-and-CSRF-Integration.md` — Architecture decision record
- `doc/02-architecture/adr/ADR-FE-004-Tenant-Context-and-Client-Cache-Isolation.md` — Architecture decision record
- `doc/02-architecture/adr/ADR-FE-005-Routing-Error-Handling-and-SPA-Host-Contract.md` — Architecture decision record
- `doc/02-architecture/adr/ADR-FE-006-Frontend-CI-and-Quality-Gates.md` — Architecture decision record
- `doc/02-architecture/adr/ADR-TEMPLATE.md` — Architecture decision record
- `doc/02-architecture/adr/README.md` — Architecture decision record

### `doc/03-domain` (2)

- `doc/03-domain/Commerce-Lifecycle.md` — Living reference or supporting specification
- `doc/03-domain/Domain-Model.md` — Living reference or supporting specification

### `doc/04-api` (5)

- `doc/04-api/API-Errors-and-Validation.md` — Living reference or supporting specification
- `doc/04-api/API-Reference.md` — Living reference or supporting specification
- `doc/04-api/Frontend-API-Contract-Strategy.md` — Living reference or supporting specification
- `doc/04-api/Platform-Admin-and-Merchant-Invitations.md` — Living reference or supporting specification
- `doc/04-api/Public-Order-Tracking.md` — Living reference or supporting specification

### `doc/05-data` (13)

- `doc/05-data/Commerce-Data-Model-Review-and-Decision-Register.md` — Proposed target architecture
- `doc/05-data/Data-Dictionary.md` — Living reference or supporting specification
- `doc/05-data/Database-Architecture.md` — Living reference or supporting specification
- `doc/05-data/EF-Migrations.md` — Living reference or supporting specification
- `doc/05-data/Phase-7.1-Implementation-Readiness-Reviewed.md` — Work package / audit / historical snapshot
- `doc/05-data/Phase-7.1-WP-00-Implementation-Prompt-Reviewed-v2.md` — Work package / audit / historical snapshot
- `doc/05-data/Relationship-Integrity-Audit.md` — Work package / audit / historical snapshot
- `doc/05-data/RetailFlow_Consolidated_Engineering_Execution_Pack_v1.0.md` — Living reference or supporting specification
- `doc/05-data/Target-Data-Model-and-ERD.md` — Proposed target architecture
- `doc/05-data/Tenant-Integrity-Phase-1-Remediation.md` — Work package / audit / historical snapshot
- `doc/05-data/Tenant-Integrity-Phase-2-Return-Concurrency.md` — Work package / audit / historical snapshot
- `doc/05-data/Tenant-Integrity-Phase-3-COD-Ledger-Append-Only.md` — Work package / audit / historical snapshot
- `doc/05-data/WP-05-Architecture-Decision-Addendum.md` — Work package / audit / historical snapshot

### `doc/06-security` (24)

- `doc/06-security/ASVS-5.0-Security-Requirements-Matrix.md` — Security assessment / specification / historical evidence
- `doc/06-security/ASVS-MAP-QUALITY-01-R1-Independent-Review.md` — Security assessment / specification / historical evidence
- `doc/06-security/ASVS-MAP-QUALITY-01-Report.md` — Security assessment / specification / historical evidence
- `doc/06-security/Frontend-Session-and-CSRF-Integration.md` — Security assessment / specification / historical evidence
- `doc/06-security/Merchant-MFA-End-to-End-Implementation.md` — Security assessment / specification / historical evidence
- `doc/06-security/OWASP-Verification-Matrix.md` — Security assessment / specification / historical evidence
- `doc/06-security/README.md` — Security assessment / specification / historical evidence
- `doc/06-security/SEC-BACKUP-01-Implementation-Record-2026-12-20.md` — Security assessment / specification / historical evidence
- `doc/06-security/SEC-CODE-03-Rate-Limiting-Architecture-Decision.md` — Security assessment / specification / historical evidence
- `doc/06-security/SEC-SUPPLY-01-Supply-Chain-Security-Assessment.md` — Security assessment / specification / historical evidence
- `doc/06-security/SECURITY-ASSURANCE-PROGRAM.md` — Security assessment / specification / historical evidence
- `doc/06-security/Security-Architecture.md` — Security assessment / specification / historical evidence
- `doc/06-security/Security-Assessment-and-Remediation-Plan.md` — Security assessment / specification / historical evidence
- `doc/06-security/Security-Gap-Register.md` — Security assessment / specification / historical evidence
- `doc/06-security/Security-Hardening-Execution-2026-12-18.md` — Security assessment / specification / historical evidence
- `doc/06-security/Security-Implementation-Update-2026-12-09.md` — Security assessment / specification / historical evidence
- `doc/06-security/Security-Remediation-Backlog.md` — Security assessment / specification / historical evidence
- `doc/06-security/Security-Sign-Off.md` — Security assessment / specification / historical evidence
- `doc/06-security/Security-Test-Matrix.md` — Security assessment / specification / historical evidence
- `doc/06-security/Stage-2-Owner-Decisions.md` — Security assessment / specification / historical evidence
- `doc/06-security/Stage-2-Risk-Assessment-and-Architecture-Decisions.md` — Security assessment / specification / historical evidence
- `doc/06-security/Threat-Model.md` — Security assessment / specification / historical evidence
- `doc/06-security/WP-SEC-01-Pre-Authentication-MFA-CSRF-Remediation.md` — Security assessment / specification / historical evidence
- `doc/06-security/WP-SEC-02-MFA-Session-Assurance-Remediation.md` — Security assessment / specification / historical evidence

### `doc/07-quality` (3)

- `doc/07-quality/CI-Pipeline.md` — Living reference or supporting specification
- `doc/07-quality/Frontend-CI-Quality-Gates.md` — Living reference or supporting specification
- `doc/07-quality/Testing-Strategy.md` — Living reference or supporting specification

### `doc/08-operations` (10)

- `doc/08-operations/Brevo-Transactional-Email-Setup.md` — Living reference or supporting specification
- `doc/08-operations/Configuration-Reference.md` — Living reference or supporting specification
- `doc/08-operations/Deployment-Runbook.md` — Living reference or supporting specification
- `doc/08-operations/Health-and-Operations.md` — Living reference or supporting specification
- `doc/08-operations/Incident-Response-Runbook.md` — Living reference or supporting specification
- `doc/08-operations/Local-Development.md` — Living reference or supporting specification
- `doc/08-operations/Performance-Engineering-Workstream.md` — Living reference or supporting specification
- `doc/08-operations/Production-HTTPS-Deployment-Guide.md` — Living reference or supporting specification
- `doc/08-operations/Resilience-and-Observability.md` — Living reference or supporting specification
- `doc/08-operations/Wave3-Production-Readiness-Runbooks.md` — Living reference or supporting specification

### `doc/09-traceability` (2)

- `doc/09-traceability/Feature-Code-Test-Matrix.md` — Living reference or supporting specification
- `doc/09-traceability/Frontend-Standards-Traceability-Matrix.md` — Living reference or supporting specification

### `doc/10-open-items` (1)

- `doc/10-open-items/Production-Gaps-and-Decision-Backlog.md` — Living reference or supporting specification

### `doc/11-references` (3)

- `doc/11-references/Frontend-Official-Documentation-Register.md` — External references
- `doc/11-references/Security-Standards-and-Practitioner-References.md` — Security assessment / specification / historical evidence
- `doc/11-references/Standards-and-References.md` — External references

### `doc/README.md` (1)

- `doc/README.md` — Governance / index

## 5. Known synchronization boundaries and follow-up work

- `doc/01-product/merchant-dashboard-discovery/` contains many dated audit/discovery/work-package records. They remain preserved as history and are not all re-authored as current requirements.
- `doc/06-security/` contains current living pointers and extensive historical ASVS/security/implementation evidence. The security decision remains `Not Ready for Production Security Sign-Off`; this documentation pass is not a security reassessment.
- `doc/08-operations/` contains configuration, production, incident, resilience and deployment guides. Some guides originated from archived snapshots or prior branch reviews; verify the deployment commit and real environment before treating their checks as complete.
- `doc/05-data/Relationship-Integrity-Audit.md` and other Phase records preserve earlier database audit observations. Do not overwrite historical conclusions; reconcile them in a new dated record.
- The inventory includes itself in the 136-document branch total; the 131-document source-main total excludes the four target architecture docs and this new inventory.
- `ADR-018` and the Target ERD remain Proposed. No application code, EF Core migration, schema or database was changed by this documentation update.

## 6. Maintenance rule

When adding a new document:
- Add it to the inventory and `doc/README.md` tree in the same PR.
- Add front matter/status metadata: document status, update date, source baseline SHA, scope, owner, and links to evidence.
- Mark whether it is `Current`, `Proposed`, `Historical`, or `External Reference`.
- Keep the document path and links stable; use ADRs for long-lived architectural decisions.
