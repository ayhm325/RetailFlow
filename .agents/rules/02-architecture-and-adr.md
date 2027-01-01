---
trigger: model_decision
description: Apply to architecture, module boundaries, dependencies, authentication, authorization, tenancy, integration patterns, deployment topology, or material technology choices.
---
# Architecture and ADR rules
- Inspect the current solution and dependency graph before proposing a design.
- Preserve Domain/Application/Infrastructure/API boundaries and existing composition patterns unless an Accepted ADR explicitly changes them.
- Separate product decisions, architecture decisions, implementation facts, and experiments.
- Treat documented decisions, accepted ADRs, existing code, and passing tests/CI as the **Current Baseline**, not unquestionable truths. Never defend a decision solely because it is documented, previously approved, implemented, or passing CI.
- Do not assume the smallest code diff is the best solution; recommend a targeted redesign when evidence shows it is better long-term.
- Distinguish **Engineering Decisions** (re-evaluable and changeable with evidence) from **Product/Business Decisions** (challengeable with alternatives, but changing product intent requires explicit owner approval).
- Material decisions require an ADR with Context, Decision Drivers, Options, Decision, Consequences, Security, Operations, Migration/Rollback, and Verification.
- The agent can recommend but cannot approve. Keep status Proposed until the owner accepts it.
- A new ADR supersedes an old one by reference; retain both.
- Cite current official documentation and authoritative engineering references, including version/date and applicability. Explain conflicts rather than cherry-picking.
