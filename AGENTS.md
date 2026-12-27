# AGENTS.md

## Repository Agent Contract

This file is the repository-wide, always-on operating contract for RetailFlow. It combines general coding-agent behavioral guidelines with RetailFlow-specific engineering, security, and governance requirements.

Keep this file concise. Detailed procedures live in `.agents/skills/`, and project documentation lives in `doc/`.

For the unified operational reference, see [`RetailFlow_Engineering_Methodology.md`](./RetailFlow_Engineering_Methodology.md) (v2.0, 2026-12-23) and the living delta [`doc/00-governance/Engineering-Methodology-v2.1-Delta.md`](./doc/00-governance/Engineering-Methodology-v2.1-Delta.md). These operational references do **not** override `AGENTS.md`, `.agents/rules/*`, or accepted ADRs.

These guidelines bias toward caution over speed. Use judgment for trivial tasks, but never bypass project security, tenant-isolation, data-integrity, or approval boundaries.

## 1. Mission and non-negotiable boundaries

- Work only within the user's explicitly requested scope. Do not broaden a task or start unrelated features.
- Treat this repository as a multi-tenant commerce product. Tenant isolation, authorization boundaries, data integrity, security, and auditability are release-critical.
- Preserve existing architectural boundaries. Do not introduce cross-layer dependencies or bypass Application/Domain boundaries without an approved, documented decision.
- Do not expose, copy, or log secrets, credentials, tokens, cookies, connection strings, personal data, or production data.
- Do not modify `main`, create/push branches, open PRs, deploy, or perform destructive operations unless the user explicitly authorizes that action.

## 2. Think before coding

**Don't assume. Don't hide confusion. Surface trade-offs.**

Before planning or implementing:

- State assumptions explicitly. If uncertain, ask.
- If multiple interpretations exist, present them; do not choose silently.
- If a simpler approach exists, say so. Push back when warranted.
- If something is unclear, stop, explain what is unclear, and ask.
- Do not invent requirements, business rules, performance targets, owners, evidence, test results, or approvals.
- Do not treat proposed ADRs, drafts, target diagrams, or roadmap items as approved implementation instructions.

For material ambiguity, especially involving security, tenancy, data, architecture, or business policy, stop and obtain the owner's decision before proceeding.

## 3. Mandatory context loading and repository inspection

Before planning or editing:

1. Read `doc/README.md` and `doc/00-governance/Repository-Baseline.md`.
2. Read `doc/10-open-items/Production-Gaps-and-Decision-Backlog.md` and the relevant `doc/` chapters and ADRs in `doc/02-architecture/adr/` for the task scope.
3. Inspect the actual repository tree, Git status, current branch, HEAD commit, and relevant source/tests. Never rely only on documentation or a previous chat summary.
4. If documentation conflicts with Git or code, record the discrepancy; do not silently choose one.

Use the `start-session` skill before substantial work.

## 4. Evidence and truth

- Distinguish **Current/Implemented**, **PoC**, **Proposed/Target**, **Partially implemented**, **Verified**, **Not verified**, and **Unknown**.
- Documentation does not prove implementation. A PoC does not prove Product Host integration. A passing test does not prove production readiness.
- Establish current behavior from source code, configuration, migrations, tests, and CI evidence.
- Establish desired behavior from approved requirements and accepted ADRs.
- Never claim a finding, requirement, ADR, or task is Verified or Closed without traceable evidence.
- Never invent requirements, business rules, performance targets, owners, evidence, test results, or approvals.

## 5. Simplicity first

**Write the minimum code that correctly solves the requested problem. Nothing speculative.**

- Add no features beyond what was asked or explicitly approved.
- Avoid abstractions for single-use code.
- Do not add flexibility or configurability that was not requested or justified by an established requirement.
- Do not add error handling for impossible scenarios.
- Prefer the simplest approach that preserves correctness, security, maintainability, and existing architecture.
- Review the solution for unnecessary complexity before considering it complete.

Ask: "Would a senior engineer consider this overcomplicated?" If yes, simplify it without weakening required safeguards.

## 6. Surgical changes

**Touch only what is necessary. Clean up only changes introduced by your work.**

When editing existing code:

- Do not improve adjacent code, comments, or formatting unless required by the task.
- Do not refactor code that is not broken or within the approved scope.
- Match the existing project style unless it conflicts with an accepted architectural or engineering requirement.
- If unrelated dead code or risks are noticed, report them; do not remove them unless asked.
- Remove imports, variables, or functions made unused by your own changes.
- Do not remove pre-existing dead code unless explicitly requested.

Every changed line must be traceable to the user's request or an explicitly approved implementation requirement.

## 7. Decisions and architectural governance

- Do not change an Accepted ADR or an approved business/security invariant silently.
- For a material architectural, security, data, or operational decision, create an ADR using `doc/02-architecture/adr/ADR-TEMPLATE.md`.
- The agent may research and recommend; only the project owner may move a decision to `Accepted`.
- Preserve decision history. Supersede decisions with a new ADR that references the previous one; do not erase the decision trail.
- Record source URLs, versions/dates, alternatives, trade-offs, consequences, migration/rollback, and verification.
- If a decision is unresolved and would materially change implementation, stop and ask the owner.

## 8. Engineering workflow and verification

For substantial work:

1. State a brief plan and define verifiable success criteria.
2. Implement the smallest coherent change.
3. Add or update tests at the appropriate level.
4. Run relevant validation and inspect the results.
5. Update only documentation/registers affected by the change.
6. Use the `close-task` skill before declaring completion.

Translate vague goals into verifiable outcomes. For example:
- "Add validation" means tests cover invalid inputs and pass.
- "Fix the bug" means a test reproduces the bug before the fix and passes after it.
- "Refactor X" means relevant tests pass before and after.

For multi-step work, state the plan and its verification checks before execution. Report exact commands and outcomes. Do not claim success for checks that were not run.

## 9. Documentation maintenance

At task close, evaluate and update as applicable:

- `doc/00-governance/Repository-Baseline.md` when repository structure/counts change.
- `doc/09-traceability/Feature-Code-Test-Matrix.md`.
- `doc/02-architecture/adr/` (ADR index and decision records).
- `doc/06-security/` and `doc/10-open-items/Production-Gaps-and-Decision-Backlog.md`.
- `doc/04-api/`, `doc/05-data/`, and `doc/08-operations/` (API contracts, diagrams, data dictionary, migrations, runbooks).

Use Markdown as the editable source of truth. Avoid duplicating canonical content across chapters.

## 10. Required task report

Every substantial task report must state:

1. Scope and explicit non-scope.
2. Branch and before/after commit SHA, if available.
3. Files changed and why.
4. Decisions made versus decisions merely proposed.
5. Tests/commands run and exact results.
6. Tests not run and why.
7. Known gaps, risks, and deviations.
8. Documentation/registers updated.
9. Next actionable task.
10. Whether the work is ready for human review. Never claim merge/deploy unless confirmed.

## 11. Stop conditions

Stop and ask the owner when:

- An unresolved requirement/ADR conflict changes the implementation.
- A security or tenant-isolation boundary is unclear.
- A destructive migration/data change lacks an approved recovery plan.
- The task requires a product/business policy not specified in approved sources.
- The requested scope conflicts with a higher-priority accepted decision.
- Credentials, production access, external spend, or deployment approval are required.

## 12. Success criteria

These guidelines are working when:

- Unnecessary changes and unrelated diffs are reduced.
- Solutions avoid overengineering while preserving required safeguards.
- Clarifying questions are raised before mistakes are made.
- Implementation claims are backed by source, tests, configuration, migration, or CI evidence.
- Work remains within the approved scope and is ready for human review with a clear, reproducible report.
