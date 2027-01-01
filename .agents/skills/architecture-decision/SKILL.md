---
name: architecture-decision
description: Research and prepare an evidence-based Architecture Decision Record for a material RetailFlow decision without self-approving it.
---
# Architecture decision workflow

1. **Identify the Current Baseline:** State the decision question, the problem it solves, its original rationale, and why it is being reviewed. Treat existing ADRs, code, and passing CI as a baseline—not proof that the design is optimal.
2. **Read Context & Classify Decision Type:** Inspect related ADRs, requirements, security rules, docs, and code. Classify the item as an **Engineering Decision** (re-evaluable with evidence) or a **Product/Business Decision** (flaws may be exposed, but changing product intent requires explicit owner approval).
3. **Research & Verify:** Review current official documentation first (e.g., Microsoft Learn, SQL Server, OWASP) and reputable engineering standards. Record URL, title, version/publication date, access date, and what each source supports.
4. **Practical Comparison:** Compare at least two viable alternatives used in mature production systems (not only theoretical options). Do not bias toward the smallest diff if a redesign is stronger long-term.
5. **Engineering Audit:** Evaluate alternatives across **Security, Scalability, Performance, Maintainability, Concurrency, Operational Complexity**, correctness, cost, migration, rollback, and lock-in.
6. **Issue Recommendation:** Clearly recommend **Keep**, **Modify**, or **Replace**, backed by evidence, trade-offs, risks, unresolved decisions, and measurable validation criteria.
7. **Update Documentation Upon Approval:** Create a Proposed ADR (superseding old ADRs by reference while preserving history) using `doc/02-architecture/adr/ADR-TEMPLATE.md`, update `doc/02-architecture/adr/README.md`, link findings in `doc/10-open-items/Production-Gaps-and-Decision-Backlog.md`, and plan corresponding tests and migrations.
8. **Governance Boundary:** Do not self-approve (`Accepted`), silently alter an accepted ADR, or change product/business intent without explicit owner approval.
