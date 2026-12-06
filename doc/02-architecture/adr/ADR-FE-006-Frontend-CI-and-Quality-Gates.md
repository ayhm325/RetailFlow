# ADR-FE-006: Frontend CI and Quality Gates

- **Status:** Proposed
- **Decision:** introduce lockfile install, generation, type-check, lint, unit test and production build at foundation; phase browser/a11y/supply-chain/visual/performance gates as artifacts exist.
- **Context/evidence:** current workflows have no Product Host frontend gates.
- **Alternatives:** delaying all gates, or asserting unmeasured performance budgets.
- **Consequences:** adds CI work only after separate approval; Core Web Vitals thresholds require a measured baseline.
