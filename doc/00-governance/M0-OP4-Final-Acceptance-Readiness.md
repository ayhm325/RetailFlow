# M0-OP4 — Final ADR-018 Package Reconciliation & Owner Acceptance Readiness

**Document Status:** `ACCEPTED_BY_OWNER` *(Project Owner accepted the reconciled `ADR-018` package on `2026-12-27`; closes `M0-OP4` only)*
**Prepared Date:** `2026-12-26` | **Accepted Date:** `2026-12-27`
**Documentation Branch:** `feature/store-ownership-governance` *(committed on the existing feature branch per Owner direction; this document does **not** exist on `main` @ `3701477e25f9d0f505e8caa7f61c7acc06350fb1`)*
**Reviewed `origin/main` Source Baseline:** `3701477e25f9d0f505e8caa7f61c7acc06350fb1` *(PR #140 merged)*
**PR #133 Status:** **MERGED** (`6beb4e14a275d51669a0775b0187d13386fe36ce`, `2026-12-24T11:26:33Z`)
**`main` Baseline CI Evidence (`3701477` only — does NOT validate changes on `feature/store-ownership-governance`):**
- `RetailFlow CI #1240` (`51829279965`): `completed / success` — **15/15 jobs passed**
- `RetailFlow Security and Supply Chain #685` (`51829279958`): `completed / success` — **3 success, 2 skipped PR-only checks** (`Dependency Review (PR)`, `RetailFlow Security Gate` — **not** executed/passed on push)
- `CodeQL #526` (`51829279538`): `completed / success`

**Feature Branch CI Status (prior commit `0c1e479a156a9b2a6d26a16dff21c0515cd5bb1d` before this correction commit):**
- `RetailFlow Security and Supply Chain #699` (`51948090204`): `completed / success` — **3 success** (`Web Dependency Audit & CycloneDX SBOM`, `Secret Scanning (Gitleaks)`, `Generate CycloneDX SBOM`), **2 skipped** PR-only checks (`Dependency Review (PR)`, `RetailFlow Security Gate`).
- `RetailFlow CI #1254` (`51948090198`): `in_progress` at check time (6 jobs `completed / success`, 6 jobs `in_progress`: SQL Integration Shards 1–3 & Playwright Shards 1/3–3/3). Pushing this commit will supersede in-progress `CI #1254` due to concurrency policy.

> **Governance Rule:** This document prepares the reconciled `ADR-018` package for explicit Project Owner sign-off. It does **not** accept `ADR-018` on the Owner's behalf, close `M0-OP4`, approve `M0 GO`, authorize `M1`, or claim `PRODUCTION_READINESS`.

---

## 1. Decision-by-Decision Disposition

| Clause | Topic | Current Authority / Status | Key Boundary Preserved |
|---|---|---|---|
| **ADR-018 D1** | Vertical-neutral commerce core | **`OWNER_APPROVED`** (`2026-12-24`) | Named business ownership, bounded domain responsibility, explicit data ownership, versioned contracts, tenant-aware auth; no per-vertical forks or arbitrary merchant code. |
| **ADR-018 D2** | `StoreVerticalProfile` & `StoreSupportedVerticals` | **`OWNER_APPROVED_CLARIFICATION`** (`2026-12-24`) | 1:1 `StoreVerticalProfile`, `Selected`/`NeedsSelection`, neutral `General Retail` legacy fallback, Default Catalog match, separate from `StoreType`. |
| **ADR-018 D3** | Capabilities vs Modules | **`OWNER_APPROVED`** (`2026-12-24`) | Capability ≠ Module; separates platform availability, vertical defaults, scoped enablement, future commercial entitlement, and user/resource auth; server-side fail-closed; modular monolith initially; no generic plugin engine or registry without justified use case; preserves historical data on disable. |
| **ADR-018 D4** | Optional Electronics starter taxonomy | **`OWNER_APPROVED`** (`2026-12-24`) | Blank-by-default Store creation; Store `Categories`/`Brands` only; additive-only; sequential idempotence & first-run partial customization tested; concurrent/retriable callers **prohibited** until per-Store serialization or bounded conflict reconciliation is added and tested. |
| **ADR-018 D5** | `Attribute`, `Option`, `Variant`, `ProductGroup` | **`OWNER_APPROVED_CLARIFICATION`** (`2026-12-24`) | Store-scoped `ProductGroup` referencing `(StoreId, StoreListingId)` from same Store; distinct from `ProductVariant`, `ProductCollection`, and Bundles/Kits; physical schema/API/UI deferred post-Stage 3B. |
| **ADR-018 D6–D12** | Ownership, Catalog, Pricing, Identity, Inventory | **Superseded / Governed by Accepted `ADR-019`** (`2026-12-24`) | Model C (`MerchantAccount 1:N Store`, `Catalog`-owned canonical `Product`/`ProductVariant`, Store-specific `StoreListing`/`StoreVariantOffer`/prices/inventory, membership identity separate from `StoreCustomerProfile`, Option A `InventoryItem`). |
| **ADR-018 D13** | Authority & evidence hierarchy | **`OWNER_APPROVED`** (`2026-12-24`) | Accepted ADRs → Target Domain Model (logical) → Roadmap (planning only) → exact source/migrations (repo state) → authorized read-only DB evidence (live DB state) → historical research (supporting only where non-conflicting). |
| **ADR-019 D1–D6** | Model C Amendment | **`ACCEPTED`** (`2026-12-24`; `D1–D6` approved `2026-12-23`) | Partial amendment of `ADR-018` D6–D12; closes `ADR-018-F-01` only (separate from M0 Risk Register `F-01`). |

---

## 2. Revalidated Source Baseline (`main` @ `3701477e25f9d0f505e8caa7f61c7acc06350fb1`)

Verified directly from repository files on `2026-12-26`:

| Metric / Fact | Value at `3701477` | Notes |
|---|---|---|
| Tracked files (`git ls-files`) | **1415** | `doc/**/*.md` + `doc/*.md`: **242** |
| EF Core / Identity / DataProtection packages | **`10.0.16`** | In `RetailFlow.Infrastructure.csproj` |
| `DbSet<T>` declarations (`RetailFlowDbContext.cs`) | **42** | 40 `public` + 2 `internal` (`ProductSkuRegistryEntries`, `CartAddOperations`) |
| Model-snapshot `ToTable` mappings | **49** | All unique; includes `PlatformAuditLogs` and `AspNet*` |
| EF Core migration classes | **52** | Last 3: `AddPlatformAuditLogs`, `AddStoreLifecycleEvidenceAndAuditTrace`, `ExpandPlatformAuditLogEvidenceModel` |
| Snapshot `HasForeignKey` calls | **76** | **45** composite (>1 column) *(vs historical `b8a091b`: 44)* |
| `ProductSkuRegistry` SQL triggers | **2** | `TR_Products_ProductSkuRegistry`, `TR_ProductVariants_ProductSkuRegistry` |
| `HasQueryFilter` usages in `src/` | **0** | Confirmed via full `src/` scan |
| Raw SQL / bulk / ADO.NET sites in `src/` (excl. `Migrations/`) | **56** | `1` `FromSqlInterpolated`, `10` `ExecuteSqlInterpolated`, `3` `ExecuteSqlRaw`, `6` `GetDbConnection`, `17` `ExecuteUpdateAsync`, `19` `ExecuteDeleteAsync` |
| `Store.cs` | Store-scoped | No `MerchantAccountId` or `PrimaryVertical`; `StoreType` only (`Physical` / `OnlineOnly`) |
| `MerchantInvitationConfiguration.cs` | `CK_MerchantInvitations_Role` | Retains `[Role] = 2` (`MerchantOwner`-only) |
| `ElectronicsCatalogDefaults.AddMissing` call sites | **0** in `src/` | Unexposed helper; called only in `ElectronicsCatalogDefaultsTests.cs` |
| **Live database state** | **`NOT VERIFIED`** | No production database access authorized by this task |

---

## 3. Decision 4 (`ElectronicsCatalogDefaults`) Audit & Test Evidence

- **Blank-by-default:** **PASS** — zero production call sites in `src/`.
- **Additive-only:** **PASS** — skips existing Store `Categories` and `Brands` by slug without overwriting merchant customizations.
- **Sequential idempotence:** **PASS** — tested in `CreateStoreAsync_CreatesBlankStore_And_AddMissing_DoesNotOverwriteMerchantCustomizations`.
- **First-run partial customization:** **PASS** — `AddMissing_FirstRunOnPartiallyPopulatedStore_PreservesPreExistingMerchantCustomizations` added in `tests/RetailFlow.Api.IntegrationTests/ElectronicsCatalogDefaultsTests.cs` (pre-existing customized `"monitors"` Category and `"asus"` Brand). LocalDB `-c Release` run: **`Passed: 2, Failed: 0, Skipped: 0, Total: 2`** (`Duration: 1 s`).
- **Concurrency/retriable invocation (`AddMissingAsync`, updated 2026-12-27):** **HARDENED (`961da08`, LocalDB `6/6 PASS`)** — `ElectronicsCatalogDefaults.AddMissingAsync` acquires a transaction-scoped SQL Server `sys.sp_getapplock` (`RetailFlow:CatalogDefaults:{storeId:N}`, `@LockMode='Exclusive'`, `@LockOwner='Transaction'`, `@DbPrincipal='public'`, `@LockTimeout=5000`, fail closed on `ReturnCode < 0`) and enlists in an active caller transaction (`Database.CurrentTransaction`) without committing/rolling it back (or opens and commits a local transaction). Sync `AddMissing` is marked `[Obsolete("Use AddMissingAsync for concurrency-safe seeding.")]`. LocalDB `-c Release` run with zero `Task.Delay`: **`Passed: 6, Failed: 0, Skipped: 0, Total: 6`** (`Duration: 8 s`), including RED race proof on sync `AddMissing`, concurrent `AddMissingAsync` (`Barrier(2)` → `(20, 60)` created), `sys.dm_tran_locks` waiter verification (`request_status = N'WAIT'`), and fail-closed timeout (`ReturnCode=-1`, `0` rows). `0` production call sites remain in `src/`.

---

## 4. Cross-Document Consistency Reconciliation (`2026-12-26`)

| File | Reconciliation Applied |
|---|---|
| `doc/02-architecture/adr/ADR-019-ADR-018-Model-C-Amendment.md` | Aligned `M0-OP4` status line from stale `PENDING_OWNER_DECISION` → `PENDING_FORMAL_PACKAGE_ACCEPTANCE`. |
| `doc/00-governance/ADR-018-Post-ADR019-Architecture-Review.md` | Updated PR #133 status (`MERGED` at `6beb4e1`), added `3701477` / CI #1240 / Security #685 / CodeQL #526 evidence while preserving `f129f0b` historical context. |
| `doc/00-governance/ADR-018-Target-Domain-Model.md` | Added `2026-12-26` verified `3701477` counts while preserving historical `b8a091b` and `f129f0b` notes. |
| `doc/00-governance/ADR-018-Implementation-and-Migration-Roadmap.md` | Added `2026-12-26` verified `3701477` counts and raw SQL breakdown. |
| `doc/00-governance/ADR-018-Final-Review-Addendum.md` | Added `2026-12-26` verified `3701477` counts. |
| `doc/00-governance/Repository-Baseline.md` | Added `2026-12-26` delta note for `3701477` and CI #1240 / Security #685 / CodeQL #526. |
| `doc/00-governance/M0.6-Governance-Decision-Matrix.csv` | Updated `M0-OP4-ADR018` recommendation to reference merged PR #133, `3701477`, CI #1240, and this readiness record. |
| `doc/README.md` | Updated baseline pointer to `main` @ `3701477`, branch `docs/m0op4-final-reconciliation`, and verified `242` Markdown count. |
| `doc/10-open-items/Production-Gaps-and-Decision-Backlog.md` | Updated pointer to `3701477` and linked this readiness record. |

Historical review documents (`M0.6-M0-OP4-ADR-018-Decision-Review.md`, `M0-Risk-Register.md`, older `doc/05-data/*` research) retain their dated supersession notices unchanged.

---

## 5. D4 Implementation-Brief Follow-Ups & Deferred Scope

**Not Owner-decision blockers (implementation-brief follow-ups for M1 / Stage 3B):**
- Cross-table `Catalog SKU` uniqueness across `Product` + `ProductVariant` within a `Catalog` (`ProductSkuRegistry` replacement).
- Cross-table `Store SKU` uniqueness across `StoreListing` + `StoreVariantOffer` within a `Store`.
- `Manufacturer` identity & `MPN` uniqueness scope (`Brand` ≠ `Manufacturer`).
- `GTIN` coexistence across independent `Catalogs` without automatic product merging.
- External canonical taxonomy provider selection.
- Stage 3B discovery: `ProductOptions` / `ProductOptionValues`, `ProductVariantOptionValues`, `ProductImages → MediaAssets`, and `CustomerReturnItems.RestockedVariantId`.

**Explicitly deferred capabilities:**
- `ProductGroup` / `ProductGroupMember` (Store-scoped storefront presentation — post-Stage 3B work package with approved use-case brief).
- `SalesChannel`, `StockLocation`, and `Region / Market` (Stage 4 / future work packages; not a Tenant).

---

## 6. Remaining Risks & Non-Closed Blockers

- **Architecture Review Findings (`F-02`–`F-04` — updated `2026-12-28` under `DB-12`):**
  - `F-02`: `Product.CatalogId` immutability / `StoreListings` alternate-key dependency — **`OWNER-RESOLVED — DESIGN APPROVED; IMPLEMENTATION VALIDATION PENDING`** *(Stage 3B trigger after backfill)*.
  - `F-03`: Draft Store pre-activation Default Catalog behavior — **`OWNER-RESOLVED — DESIGN APPROVED; IMPLEMENTATION VALIDATION PENDING`** *(Stage 3A atomic provisioning)*.
  - `F-04`: Historical `OrderItems` integrity & `Product.CatalogId` dependency — **`OWNER-RESOLVED — DESIGN APPROVED; IMPLEMENTATION VALIDATION PENDING`** *(Stage 3B snapshots + relational child tables + triggers)*.
  - *(Note: Design approval does NOT indicate Stage 3A or Stage 3B has started or passed. All other governance gates remain unchanged.)*
- **Separate Critical Risk:** `M0-Risk-Register.md` `F-01` (unsafe destination DB cleanup) is **separate** from closed `ADR-018-F-01`.
- **Stage 2 / 3B Execution Risk:** Stage 2 (`Identity`/`Auth`/`Membership`/`Tenant Isolation`) is `MEDIUM–HIGH / TIER 3`; Stage 3B cutover is `HIGH` risk.
- **Live DB Unknowns:** Live `AspNetUsers` duplicate-email collision count and deployed migration parity remain **`NOT VERIFIED`**.
- **Governance Gates:** `ADR-018 = ACCEPTED (2026-12-27)` | `ADR-019 = ACCEPTED` | `ADR-018-F-01 = CLOSED` | `M0-OP4 = CLOSED` | `M0 = HOLD` | `M1 = BLOCKED` | `PRODUCTION_READINESS = BLOCKED`.

---

## 7. M0-OP4 Closure Criteria Status

| # | Criterion | Status | Evidence |
|---|---|---|---|
| 1 | `ADR-018` reconciled with accepted `ADR-019`; no superseded Store-as-tenant / Option E wording presented as current authority | **PASS** | `ADR-018`, `ADR-019`, `ADR-018-Post-ADR019-Architecture-Review.md`, historical notices retained |
| 2 | Owner-approved D2 & D5 clarifications reflected consistently across ADR, Target Model, Roadmap, and governance records | **PASS** | Verified in `ADR-018`, `Target-Domain-Model`, `Roadmap`, `Owner-Decision-Proposal`, `M0.6` |
| 3 | Original Decisions 1, 3, 4, and 13 reviewed & owner-approved with explicit boundaries | **PASS** | Recorded `2026-12-24` in `Owner-Decision-Proposal.md` & `M0.6-Owner-Governance-Decision-Record.md` |
| 4 | Target Model and Roadmap agree on ownership, keys, constraints, invariants, stages, and deferred items | **PASS** | Re-checked Sections 2–4 across both files |
| 5 | Current-source evidence updated from exact verified `main` SHA (`3701477`); old `48/41` counts not reused as current | **PASS** | Verified `42` DbSets, `49` tables, `52` migrations, `76` FKs (`45` composite), `2` triggers, `0` `HasQueryFilter` |
| 6 | Cross-document consistency verified, `main` CI verified (`#1240` 15/15), and Decision 4 partial-customization / concurrency gaps dispositioned | **`PASS`** | **Main baseline CI (`#1240`, 15/15):** `PASS` for `main` @ `3701477`. **D4 concurrency hardening merged in PR #143 (`main` @ `a52b1e25185a759dcb6f060288ae6026c054be45`, commit `961da08`):** `ElectronicsCatalogDefaults.AddMissingAsync` serializes via `sys.sp_getapplock` (`RetailFlow:CatalogDefaults:{storeId:N}`, `@LockTimeout=5000`, fail closed on `ReturnCode < 0`); `ElectronicsCatalogDefaultsTests` **`6/6 PASS`** locally on LocalDB (`-c Release`, `8 s`, zero `Task.Delay`) and verified in **`RetailFlow CI` (`52097603339`, `15/15 success`)**, **`Security & Supply Chain` (`52097603297`, `5/5 success`)**, and **`CodeQL Default Setup` (`52097601067`, `4/4 success`)**. Duplicate `security-supply-chain.yml` retired in `35b00d0`. |
| 7 | Project Owner separately accepts the complete amended `ADR-018` document package | **`PASS`** | Explicitly approved by Project Owner on `2026-12-27` (Section 8 below) |

---

## 8. Owner Decision & Sign-Off

- **Decision (select one):** `[x] ACCEPT`  `[ ] REVISE`  `[ ] REJECT`
- **Scope:** Full amended `ADR-018` documentation package (`ADR-018` Decisions 1–5 & 13 + accepted `ADR-019` D1–D6 + `Target Domain Model` + `Roadmap` + this `M0-OP4-Final-Acceptance-Readiness.md` + merged D4 concurrency hardening in PR #143 @ `a52b1e25185a759dcb6f060288ae6026c054be45`).
- **Owner Name / Signature:** `Project Owner (recorded via explicit approval in session, 2026-12-27)`
- **Date:** `2026-12-27`
- **Conditions / Notes:** `Closes M0-OP4 only. M0 remains HOLD, M1 remains BLOCKED, and PRODUCTION_READINESS remains BLOCKED until separate approvals and operational gates are satisfied.`

*(Acceptance of `ADR-018` closes `M0-OP4` only. Separate approvals remain required for `M0 GO`, `M1` implementation planning/brief, migrations, database inspection/cleanup, and production deployment.)*
