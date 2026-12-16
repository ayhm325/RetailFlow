# WP-GOV-01 — GitHub Governance & Supply Chain Remediation

**Date:** 2026-12-16  
**Baseline:** `main` at `28d1a6743bd9fac1da158891a2dec5ad7b04cb5f`  
**Working branch:** `feature/wp-gov-01-github-security`

## 1. Scope and safety boundaries

This work is isolated from the active merchant-dashboard branch. It does not modify application APIs, contracts, authentication, sessions, checkout behavior, or business logic. The uncommitted local NexaCore CSS change is outside this branch and must remain untouched.

## 2. CI failure investigation

Run [49857328248](https://github.com/ayhm325/RetailFlow/actions/runs/49857328248) (RetailFlow CI, run #384) failed only in **Frontend Browser E2E & Axe-Core — Playwright Shard 1/3**.

The following jobs passed: build, SQL Integration Shards 1–3, Redis Integration, Frontend Quality Gates, Windows PowerShell 5.1 publish compatibility, and Product Host publish-artifact verification.

The failing shard contained test timeouts in:
- Customer checkout journey (`customer-and-a11y.spec.ts`, 300 seconds).
- Storefront responsive/accessibility checks (`customer-and-a11y.spec.ts`, 150 seconds; one flaky attempt).
- Responsive layout/footer regression (`layout-regression.spec.ts`, 180 seconds).

The uploaded Playwright diagnostics were inspected. Recorded API responses in the traces were generally fast (the slowest recorded API request was about 1.2 seconds), so the available evidence does not establish an API/database regression. Browser navigation and page interactions were unusually slow in the failing shard. The snapshot showed the storefront rendered, but the test worker was terminated by its configured timeout.

### Implemented CI correction

`web/playwright.config.ts` now sets `fullyParallel: true` while retaining `workers: 1` in CI.

This changes sharding granularity from whole spec files to individual tests. The three E2E matrix jobs each provision their own ephemeral SQL Server and Redis containers and seed their own isolated test database. Therefore, distributing independent tests across those jobs does not make tests share a database. The `merchant-operations.spec.ts` suite already declares serial execution and retains that ordering requirement.

**Verification status:** source change committed on this branch; the new CI run is required to confirm shard balance and runtime. Do not mark the issue closed until all three Playwright shard jobs pass.

## 3. Supply Chain workflow and CodeQL

The repository-level Code Scanning Default Setup was reported active during the baseline investigation. The manually maintained `.github/workflows/security-supply-chain.yml` also contained two CodeQL jobs (C# and JavaScript/TypeScript), creating a duplicate-analysis/SARIF-upload conflict risk.

### Implemented source correction

The duplicate `codeql` and `codeql-web` jobs have been removed from `security-supply-chain.yml`. The workflow retains:
- Gitleaks secret scanning.
- .NET CycloneDX SBOM generation.
- Web `npm audit` and CycloneDX SBOM generation.
- Pull-request Dependency Review.

External Actions remain pinned to full commit SHAs, and the workflow's top-level permission remains `contents: read`.

### Required operational action

At baseline, the Supply Chain Security workflow was in GitHub state **`disabled_manually`**. A commit to its YAML file does not re-enable a manually disabled workflow. Re-enable it from the repository's **Actions** tab after this PR is reviewed, then run it on `main` and confirm all retained jobs pass.

Also verify in **Settings → Code security and analysis → Code scanning** that Default Setup remains enabled and covers the intended C# and JavaScript/TypeScript code. Keep exactly one CodeQL analysis owner; do not restore the removed jobs unless Default Setup is deliberately disabled and the replacement workflow is tested.

## 4. `main` ruleset baseline

The active repository ruleset is `protect-main` (ID `28072063`). The baseline investigation recorded:
- Pull requests are required.
- Branch deletion and non-fast-forward updates are blocked.
- Strict required-status-check policy is enabled.
- No bypass actors are configured.
- Required approval count is currently `0`.
- The sole required context is `Build, SQL Integration & Playwright E2E`.

The approval count remains zero because the repository currently has only one collaborator/administrator. Requiring an approval from the same sole maintainer would not provide an independent review and would make routine PR merging impractical. Revisit the approval requirement after adding an independent reviewer.

The current required context is insufficient on its own: run #384 shows that the named build context passed while Playwright Shard 1/3 failed. After a clean run validates the exact published check names, update `protect-main` to require the separate critical jobs:
- SQL Integration Shards 1, 2, and 3.
- Redis Integration.
- Frontend Quality Gates.
- Windows PowerShell 5.1 publish compatibility.
- Product Host publish-artifact verification.
- Playwright Browser E2E Shards 1/3, 2/3, and 3/3 (when E2E is enabled).

Do not add speculative or conditionally absent contexts as required checks. Confirm each exact check name and integration source from a completed successful run first.

The ruleset itself was not changed in this branch. It requires a GitHub repository-administration update after the status-check names are verified.

## 5. Remaining repository-level controls

The baseline investigation also reported repository-level security controls as disabled or not enabled: Dependabot security updates, secret scanning, and secret-scanning push protection. Re-check current availability and state in **Settings → Code security and analysis**. Enable the controls supported for this public repository, then verify their resulting state. Do not infer that Gitleaks in Actions is equivalent to GitHub Secret Scanning or push protection.

No `CODEOWNERS` file exists. Do not add a nominal code-owner rule while there is no independent owner/reviewer. Revisit when repository ownership is shared.

## 6. Exit criteria

WP-GOV-01 is not complete until:
1. The PR CI run passes all required build, integration, frontend, publish, and three Playwright shard jobs.
2. Supply Chain Security is re-enabled and its Gitleaks, .NET SBOM, web audit/SBOM, and Dependency Review jobs pass.
3. Code Scanning Default Setup is confirmed as the sole active CodeQL source.
4. The `protect-main` required checks are updated using verified context names.
5. Available GitHub repository security controls are enabled and verified.
6. A final independent review confirms the ruleset and workflows do not block valid PRs or allow failed critical checks through.

Until these criteria are met, report this work as **implemented in a review branch; operational verification pending**, not as a completed security sign-off.
