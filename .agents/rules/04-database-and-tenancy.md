---
trigger: model_decision
description: Apply to SQL Server, EF Core, schema, migrations, tenant isolation, data ownership, constraints, indexes, transactions, or persistence changes.
---
# Database and tenant isolation
- Treat tenant isolation as a server-enforced security boundary, not a UI, slug, route, cookie-path, or CORS convention.
- Derive tenant identity from trusted server-side resolution; never trust caller-supplied StoreId as authorization evidence.
- Review composite foreign keys, unique indexes, check constraints, row-version/concurrency behavior, query filters/projections, and cross-tenant negative tests.
- Design transactions around the full business invariant. For idempotency, verify atomic claim, unique constraint, duplicate/concurrent retry behavior, and replay semantics.
- Separate current schema from target schema. Derive current ERD from migrations/schema evidence, not desired diagrams.
- Never run destructive migration or data rewrite without explicit owner approval, backup/restore plan, and tested recovery path.
- Every composite FK must target an **exact** principal PK or dedicated Alternate Key in identical column order and SQL type—never a left-prefix subset of a longer key. Include every FK-targeted AK in the Index Register.
- In SQL Server, a nullable composite FK skips validation if *any* column is `NULL`. For optional paired references (e.g., `VariantId` + `StoreVariantOfferId`), require a same-row paired-nullability `CHECK` constraint across all applicable tables (including historical ledgers like `InventoryAdjustments`).
- Never claim a SQL Server `CHECK` constraint enforces cross-table invariants (e.g., vertical compatibility, parent `StoreListing.Price` comparison when `Offer.Price IS NULL`, or Default Catalog existence). Document the transactional/application enforcement and locking protocol explicitly.
- Do not include columns fixed by a filtered index's `WHERE` predicate inside its key columns (e.g., use `(StoreId, Id) WHERE Status = 2 AND IsFeatured = 1`).
- Ground trigger and immutability claims in actual migration SQL and DDL—C# `private set` does not prevent direct SQL updates. Inspect `NOT UPDATE(...)` early returns for owner-column drift.
- Keep target SQL Server compatibility explicit: do not assume SQL Server 2025-only features (e.g., native `json` / `CREATE JSON INDEX`) are available in SQL Server 2022 CI without owner approval.
