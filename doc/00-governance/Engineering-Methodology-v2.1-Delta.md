# RetailFlow Engineering Methodology — v2.1 Delta & Living Inventory

**Baseline reference:** [`RetailFlow_Engineering_Methodology.md`](../../RetailFlow_Engineering_Methodology.md) (v2.0, 2026-12-23 — untouched)
**Delta date:** 2026-12-27
**Branch / HEAD inspected:** `docs/audit-sync-main-fbbd6245` @ `d5879795d10bb9673b2313a41746bf53809df735`
**Precedence:** Operational reference only. Does **not** override root [`AGENTS.md`](../../AGENTS.md), `.agents/rules/*`, accepted ADRs, or Product Owner decisions.

> **Baseline filename note:** No `RetailFlow_Engineering_Methodology_v2.0_2026-12-23.pdf` exists anywhere in the repository. The editable v2.0 master on disk is `RetailFlow_Engineering_Methodology.md` (224,028 bytes, dated 2026-12-23), which remains untouched.

## 1. Live `.agents/rules/` Inventory (8 files on disk)

| File | Trigger | Scope / Purpose |
|---|---|---|
| `.agents/rules/00-operating-contract.md` | `always_on` | Core RetailFlow invariants: read `AGENTS.md`, `doc/README.md`, and backlog; no invented evidence/approvals; no silent changes to Accepted ADRs; preserve tenancy/security; no extra local branches or worktrees unless requested; update docs/traceability/open items at close. |
| `.agents/rules/01-documentation-and-traceability.md` | `model_decision` | Documentation, stable IDs, Current vs Target separation, missing evidence marked `Missing/Unknown`, Markdown/Mermaid as editable masters, register updates. |
| `.agents/rules/02-architecture-and-adr.md` | `model_decision` | Layer boundaries, ADR template sections, `Proposed` until owner accepts, superseding by reference, official docs citations with versions/dates. |
| `.agents/rules/03-dotnet-backend.md` | `glob` (`**/*.cs, **/*.csproj, **/*.sln, **/*.slnx, **/*.json`) | .NET/C# boundaries (no `DbContext` in endpoints when service/handler exists), async cancellation, transactions, concurrency tokens, `ProblemDetails`, migration safety, tests. |
| `.agents/rules/04-database-and-tenancy.md` | `model_decision` | Server-enforced `StoreId` tenant isolation, composite FKs/unique indexes/row-version, idempotent transactions, Current vs Target ERD separation, no destructive migration without approval + recovery plan. |
| `.agents/rules/05-frontend-react-typescript.md` | `glob` (`**/*.tsx, **/*.ts, **/*.jsx, **/*.js, **/*.css, **/*.scss`) | API contract boundary, no browser-storage session secrets, full UI states, `react-hooks/set-state-in-effect` pattern (`reloadTick`/`settledKey` + `AbortController` + `cancelled`, no `isAr` in fetch deps), Playwright strict locators (no `.first()`/`.nth()` to hide ambiguity) and live E2E rules (no `page.route()` mocks, DTO allowlists, recursive sensitive-key exclusion). |
| `.agents/rules/06-security-testing-and-evidence.md` | `model_decision` | Threat modeling, least privilege, secret hygiene, deterministic/SQL/browser tests, `feature/**` branch naming, `cancel-in-progress: true` CI discipline, and SQL Server `sp_getapplock` test verification via `sys.dm_tran_locks`. |
| `.agents/rules/07-web-ui.md` | `glob` (`web/**`) | `web/DESIGN.md` tokens, on-demand `doc/frontend-ui-contract.md`, `frontend-design`/`shadcn`/`ui-animation` skills (no `--persist` in `ui-ux-pro-max` without approval), logical RTL/LTR properties, desktop + mobile layout verification. |

## 2. Live `.agents/skills/` Inventory (9 workspace skills on disk)

| Skill (`SKILL.md`) | Purpose & Trigger Conditions |
|---|---|
| `.agents/skills/architecture-decision/SKILL.md` | Research and prepare an evidence-based `Proposed` ADR using `ADR-TEMPLATE.md` without self-approving it. |
| `.agents/skills/close-task/SKILL.md` | Close a task with tests, traceability, documentation sync, explicit gaps/risks, and the `AGENTS.md` task report. |
| `.agents/skills/documentation-audit/SKILL.md` | Audit documentation against actual source code, migrations, tests, CI, and official technical references. |
| `.agents/skills/playwright-cli/SKILL.md` | Automate browser interactions, test web pages, and work with Playwright tests (includes 10 guides under `.agents/skills/playwright-cli/references/`). |
| `.agents/skills/release-readiness/SKILL.md` | Evaluate technical, security, operational, data recovery, and evidence gates before a release. |
| `.agents/skills/repository-review/SKILL.md` | Bounded, evidence-based review of code, architecture, tests, security, and CI for a specified scope or finding. |
| `.agents/skills/retailflow-local-verification/SKILL.md` | Windows PowerShell 5.1 guidance for LocalDB SQL Server integration tests (`-c Release`), mocked Playwright E2E, `gh` JSON parsing via `ConvertFrom-Json`, `git diff --check`, and `git ls-files` count audits. |
| `.agents/skills/start-session/SKILL.md` | Start or resume work safely by verifying branch, HEAD, working tree, baseline docs, open items, and conflicts before editing. |
| `.agents/skills/traceability-maintenance/SKILL.md` | Maintain FR/NFR/BR/UC/AC links to tests, code, commits, CI, and evidence without losing stable IDs. |

## 3. Live MCP Status Check (`shadcn`)

| Server | Status (2026-12-27) | Evidence |
|---|---|---|
| `shadcn` (workspace MCP) | **Active** | Configured in `.agents/mcp_config.json` (`npx shadcn@latest mcp`, `cwd: C:\Users\ayhm3\source\RetailFlow\web`); `web/components.json` present; live `shadcn:get_project_registries` call succeeded and returned `@shadcn` and `@react-bits`. |

*Delta from v2.0:* In `RetailFlow_Engineering_Methodology.md` v2.0 (2026-12-23), `shadcn MCP` was marked unconfirmed/uncertain in the snapshot inventory. It is now live-verified as **Active**.

## 4. CI Branch Trigger & Concurrency Rules (Verified vs Workflows)

- **Push triggers (`.github/workflows/ci.yml` & `.github/workflows/security-controls.yml`):** `main`, `feature/**`, `'fix/**'`, and `security/**` — **never `feat/**`**.
- **Pull request trigger:** `branches: ['**']` — documentation-only branches (e.g., `docs/**`) run CI on `pull_request`, not on `push`.
- **Concurrency:** Both workflows use `cancel-in-progress: true` (`ci-${{ github.ref }}` and `supply-chain-${{ github.ref }}`). Never report a cancelled CI run as passed, and avoid pushing new commits while verifying an active run unless fixing a confirmed failure.
- *Open workflow overlap (unchanged, flagged separately):* `.github/workflows/security-supply-chain.yml` shares `concurrency.group: supply-chain-${{ github.ref }}` with `security-controls.yml` and omits `security/**` from its push trigger; no workflow file was modified in this delta.

## 5. Local Verification Rules (Windows / PowerShell 5.1)

Canonical procedure lives in [`.agents/skills/retailflow-local-verification/SKILL.md`](../../.agents/skills/retailflow-local-verification/SKILL.md):

- Build and run SQL Server integration tests with **`-c Release`** so a running local `RetailFlow.Api` process does not lock `bin/Debug`.
- Set both LocalDB environment variables (without `TrustServerCertificate=True`):
  - `$env:RETAILFLOW_TEST_SQLSERVER_CONNECTION = 'Server=(localdb)\MSSQLLocalDB;Database=master;Integrated Security=true'`
  - `$env:RETAILFLOW_TEST_SQLSERVER_EXPECTED_DATA_SOURCE = '(localdb)\MSSQLLocalDB'`
- Inspect GitHub Actions JSON with **`ConvertFrom-Json`** instead of complex `--jq` filters containing escaped inner quotes (which fail in PowerShell 5.1).
- Run mocked Playwright specs against `vite dev` over HTTPS (`PLAYWRIGHT_BASE_URL=https://127.0.0.1:4173`), not `vite preview`.
- Use `git ls-files` (with both flat and nested globs) when auditing file counts, and run `git diff --check` before committing.

## 6. Clarified Tier 1 vs `plan-first` Boundary

- **Tier 1 short path:** **≤2 files** with **no behavior, data, schema, or auth/security change** (e.g., pure text/doc typo or factual sync).
- **Plan required (`plan-first`):** Any **new feature**, any **>2-file change**, or any change crossing behavior, data/schema, or auth/security boundaries (which also triggers Tier 2/3 verification).

## 7. Governance Status (Unchanged)

This delta does **not** alter any governance state: `ADR-018` remains `PROPOSED`, `M0-OP4` remains `PENDING_FORMAL_PACKAGE_ACCEPTANCE`, `D4` remains unverified/not concurrency-safe, `M0` remains `HOLD`, `M1` remains `BLOCKED`, `PRODUCTION_READINESS` remains `BLOCKED`, and `M0.5 A6` remains pending.
