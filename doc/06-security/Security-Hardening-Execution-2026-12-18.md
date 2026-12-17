# RetailFlow — Security Hardening Execution Record

**Date:** 2026-12-18  
**Work branch:** `security/production-security-hardening-2026-12`  
**Review baseline before this record:** `25a4a1fb5c9f2d1bb65d7bcd06e9a3c33559a6cc`  
**Main baseline inspected:** `b219b3da5294e64010a5dc8ea5e889f9aecef8aa`  
**Decision:** **Not Ready for Production Security Sign-off. This record is not an ASVS 5.0.0 Level 2 attestation.**

> This is an implementation and verification record for the work branch. A green unit/CI run cannot prove that a managed production service, secret store, domain, reverse proxy, backup system, or SIEM is configured correctly.

## 1. Work performed in this pass

### SEC-008 — Redis transport and identity hardening

- Production/Staging/non-Development startup now rejects Redis connection strings that do not enable TLS, use a named ACL identity (not `default`), or omit the ACL password.
- The Production Compose deployment no longer starts a password-only plaintext Redis container. It now requires an externally managed Redis endpoint through `REDIS_CONNECTION_STRING`.
- `.env.example` contains placeholders only; no real password or service credential was added.
- Added regression cases for plaintext, missing ACL user, default ACL user, and missing password.
- The live Redis integration suites that intentionally connect to disposable plaintext Redis run in explicit `Development` mode with Redis explicitly enabled. Production transport policy remains covered by startup validation tests.
- The Playwright Production host uses a per-run Redis 8 TLS certificate and named ACL user; its CA is trusted only by the ephemeral GitHub-hosted runner and removed during cleanup.

**Still required:** provision an actual managed Redis service, grant the application identity only the Redis commands and key patterns it needs, validate TLS hostname/CA and private network routing, and execute multi-instance verification against that production-representative endpoint. The CI test ACL is deliberately broad (`+@all`) because the disposable test service must support all integration scenarios; it is not the production ACL policy.

### SEC-006 — OTLP / SIEM pipeline

- Added OpenTelemetry log export for the `RetailFlow.Audit.Security` category at Warning and above.
- Formatted messages and logging scopes are excluded from this exporter to avoid forwarding arbitrary log content and high-risk values.
- The Collector forwards traces, metrics, and logs to an HTTPS OTLP/HTTP endpoint, with bearer-token authentication, batching, retry, and sending queue.
- Production Compose now fails configuration when the SIEM endpoint or ingestion token is absent.

**Still required:** enter real endpoint/token values in the production secret store, validate ingestion end-to-end, verify downstream redaction and access controls, configure alerts/retention, and run an incident-response tabletop. The SIEM delivery path has not been proven against a real provider in this pass.

### SEC-004 — Supply-chain workflow recovery

- GitHub reported the old `.github/workflows/security-supply-chain.yml` as `disabled_manually`; its source file did not mean the workflow was running.
- Added a new active workflow identity: `.github/workflows/security-controls.yml`.
- It runs Gitleaks, .NET CycloneDX SBOM generation, npm high-severity dependency audit, and Web CycloneDX SBOM generation.
- CodeQL upload jobs were removed from this workflow because GitHub rejected their SARIF uploads while repository CodeQL Default Setup is enabled. GitHub Default Setup remains the CodeQL owner; this workflow does not claim to be the CodeQL scan.
- Browser E2E is no longer conditionally skipped by `PLAYWRIGHT_E2E_ENABLED`; it is a required CI job for the workflow.
- CI branch triggers now include `security/**`.

**Still required:** confirm CodeQL Default Setup is enabled for both C# and JavaScript/TypeScript in repository settings, and establish required checks/review rules for `main`.

### Findings reconciled without unnecessary code changes

- `SEC-007` was stale as an open finding: the current `RetailFlowCookieEvents` already distinguishes enrollment from per-session MFA proof. It rejects a `MerchantOwner` session lacking `amr=mfa` when merchant MFA is required; the four-case regression suite exists in `MerchantMfaEndToEndTests`.
- `SEC-009` was stale as an open finding: `PlatformAdminEnrollment` is deliberately restricted to setup/enable/bootstrap account operations, while store-management and post-enrollment MFA operations require `PlatformAdmin`. Preserve this separation; do not lock an administrator out of initial MFA enrolment.

These two reconciliations are not new fixes from this branch. They are supported by existing code and test coverage and should be reflected in the source-of-truth register after review.

## 2. CI evidence for this branch

The first end-to-end CI attempt exposed real setup gaps rather than being declared successful:

| Run | Result | Finding |
|---|---|---|
| `50155993365` RetailFlow CI | Failure | Redis plaintext test fixtures conflicted with new Production TLS guard; Production Playwright host could not start |
| `50155993364` Security and Supply Chain | Failure | CodeQL advanced SARIF upload conflicted with GitHub Default Setup; Web SBOM validation failed |
| `50159343200` Security and Supply Chain | **Success** on `25a4a1fb5c9f2d1bb65d7bcd06e9a3c33559a6cc` | Gitleaks, .NET SBOM, `npm audit`, Web SBOM generation and structure validation passed; Dependency Review was skipped because this was a push. |
| `50159343277` RetailFlow CI | **Cancelled** | A newer push superseded this run before completion. |
| `50159791208` Security and Supply Chain | **Success** on `f2f9507293cb31bb93a689ce8f4abbc827db9cb8` | Current-head Gitleaks, .NET/Web SBOM, npm audit and Dependency Review (on PR) passed. |
| `50159791106` RetailFlow CI | **In progress** on `f2f9507293cb31bb93a689ce8f4abbc827db9cb8` | .NET build, SQL/Redis integration, Frontend quality gates and mandatory Playwright E2E were still running when this record was refreshed. |
| `50160010533` Security and Supply Chain (PR #60) | **In progress** | On PR event: Gitleaks, npm audit, Web SBOM and Dependency Review had passed; .NET SBOM was still running. |
| `50160010658` RetailFlow CI (PR #60) | **In progress** | PR-triggered CI; full result was not yet available. |

Do not treat an in-progress run as passed. Cancelled runs caused by newer pushes are not successful evidence. The successful security run on `f2f9507` does not replace the still-running RetailFlow CI result.

## 3. Operational and governance gates still open

| Gate | Why this pass cannot close it | Required evidence |
|---|---|---|
| `SEC-005` Main branch rules | GitHub Branch Protection detail endpoint returned 403 to the connected integration; no ruleset mutation action was available in this pass | Required CI checks, required review count, stale approval dismissal, force-push/deletion restrictions, bypass policy, repository setting evidence |
| CodeQL Default Setup | CI proved advanced uploads are blocked when Default Setup is enabled; settings for selected languages were not readable here | Screenshot/settings evidence showing C# and JavaScript/TypeScript enabled; successful default CodeQL analyses |
| Secret scanning / Push Protection | Gitleaks CI passed; repository-level toggles are separate controls | Verify GitHub Secret Scanning and Push Protection in repository settings |
| Production Redis | Only disposable CI Redis was exercised | Managed endpoint, dedicated least-privilege ACL user, TLS, private networking, HA/failover, rotation, and multi-instance test evidence |
| SIEM / OTLP | Pipeline configuration is present; no provider endpoint/token was supplied | Authenticated end-to-end event delivery, retention, alert tests, access-control review |
| Data Protection | Production certificate lifecycle is not provisioned by source edits | Production X.509 certificate custody, rotation, backup, restore and multi-instance protect/unprotect drill |
| SQL Server | Source and Compose are not a production database deployment | CA-validated TLS, TDE where supported/approved, SQL Audit, least-privilege identities, verified backup/restore and measured RPO/RTO |
| Email | A configured provider integration is not proof of a verified sender domain | SPF, DKIM, DMARC, provider webhooks, bounce/complaint suppression and delivery monitoring |
| Edge / Forwarded Headers | The trusted proxy topology is not known | Exact KnownProxies/KnownNetworks, edge rate limiting/WAF, HTTPS termination test, no direct untrusted path to Kestrel |
| Load and resilience | CI integration tests are not a production-like load test | Staging load profile, P95/P99, SQL/Redis saturation and degradation/recovery report |
| ASVS Stage 5 | Existing matrix contains historical mappings and requires a fresh row-by-row review | Reconciled ASVS 5.0.0 L1/L2 evidence plus separate independent reviewer and Product Owner sign-off |
| Jordan PDPL | This is a legal/governance question, not a code-only gate | Qualified Jordanian legal review, data inventory, retention and processor/cross-border assessment |
| Passkeys | Phishing-resistant MFA is a security improvement not implemented by this pass | Approved WebAuthn architecture/PoC, recovery controls and implementation tests |

## 4. Release decision

**Do not deploy this branch to Production and do not represent RetailFlow as fully secure or ASVS-certified.**

The work branch contains meaningful code and CI hardening, but it is not yet merged, its latest CI runs were still in progress at the time of this record, and production infrastructure/security-setting evidence is still missing.

## 5. Official references used

- OWASP ASVS 5.0.0: https://github.com/OWASP/ASVS/tree/v5.0.0
- NIST SP 800-218 SSDF v1.1: https://csrc.nist.gov/pubs/sp/800/218/final
- Redis TLS: https://redis.io/docs/latest/operate/oss_and_stack/management/security/encryption/
- Redis ACL: https://redis.io/docs/latest/operate/oss_and_stack/management/security/acl/
- GitHub — SARIF upload rejected when CodeQL Default Setup is enabled: https://docs.github.com/en/code-security/reference/code-scanning/sarif-files/troubleshoot-sarif-uploads/default-setup-enabled
- GitHub — Default vs Advanced code scanning setup: https://docs.github.com/en/code-security/concepts/code-scanning/setup-types
- npm SBOM: https://docs.npmjs.com/cli/commands/npm-sbom/
- OpenTelemetry .NET logging: https://opentelemetry.io/docs/languages/dotnet/logs/getting-started-aspnetcore/
