---
trigger: always_on
description: Core RetailFlow operating invariants that apply to every task.
---
# RetailFlow operating invariants
- Read root `AGENTS.md`; it is the canonical contract.
- Read `doc/README.md` and `doc/10-open-items/Production-Gaps-and-Decision-Backlog.md` before substantial work.
- Never equate target documentation, a PoC, or a proposed ADR with Product Host implementation.
- Never invent approvals, evidence, tests, requirements, owners, or performance targets.
- Do not change Accepted decisions silently; propose an ADR and wait for owner approval.
- Preserve tenant isolation, authorization, data integrity, security, and architecture.
- Keep scope narrow; no branch push, PR, merge, deployment, or destructive action without explicit authorization.
- Do not create extra local branches or Git worktrees unless explicitly requested.
- At task close, update affected documentation, traceability (`doc/09-traceability/Feature-Code-Test-Matrix.md`), and open items (`doc/10-open-items/Production-Gaps-and-Decision-Backlog.md`).
- Consult `RetailFlow_Engineering_Methodology.md` and `doc/00-governance/Engineering-Methodology-v2.1-Delta.md` before substantial work (without overriding `AGENTS.md` or accepted ADRs).
- Verify branch merge status directly via `git merge-base origin/main HEAD` and `git rev-list --left-right --count origin/main...HEAD`; never rely on chat summaries alone.
