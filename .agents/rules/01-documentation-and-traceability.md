---
trigger: model_decision
description: Apply when creating, reviewing, changing, or closing project documentation, requirements, business rules, acceptance criteria, audit findings, or traceability registers.
---
# Documentation and traceability
- Markdown, CSV, YAML, and Mermaid sources are editable masters; PDF/DOCX are generated publication artifacts.
- Maintain stable IDs. Never renumber or reuse IDs without an explicit migration map.
- Link each requirement to applicable use cases, business rules, NFRs, acceptance criteria, test IDs, source paths, CI evidence, commit SHA, status, and deviations where applicable.
- Do not use generic placeholders such as "test required" as acceptance evidence.
- Keep Current and Target artifacts distinct. Label diagrams and schemas with status and source commit.
- When evidence is missing, mark it Missing/Unknown; do not infer it.
- Update `doc/09-traceability/Feature-Code-Test-Matrix.md` and `doc/10-open-items/Production-Gaps-and-Decision-Backlog.md` when verified facts or gap statuses change.
- Separate **current repository HEAD**, **architecture source review baseline**, **active documentation branch**, and **historical evidence baselines**; never describe a feature/docs branch as `main` or committed files as uncommitted.
- Mark superseded governance/review sections with an explicit historical snapshot notice and original date rather than rewriting historical conclusions.
- Avoid generic placeholders (e.g., `<OwnerId>`, `Existing keys`) in tables, data dictionaries, or index registers; mark missing contracts explicitly as `OPEN — DISCOVERY REQUIRED` or `OPEN — QUERY WORKLOAD REQUIRED`.
- Run `git diff --check` (target exit code `0`, preferring blank lines over trailing spaces) and validate relative Markdown links before finalizing documentation edits.
- When continuing authorized work on an existing branch, fetch `origin`, verify branch/HEAD/divergence vs. `origin/main`, stage only authorized files, and push to the same branch without creating extra branches, force-pushing, or merging to `main`.
