# M0-OP4 — Formal ADR-018 Package Acceptance Readiness Dossier

**Date:** `2026-12-26`
**Task:** `RF-19` (Phase D)
**Repository:** `ayhm325/RetailFlow` · Branch: `feature/store-ownership-governance` · HEAD: `4f56cd5dfe48150767b616b023c49dd4dd319406` (`10 commits ahead, 0 behind origin/main`)
**Package Status:** **`PENDING_FORMAL_PACKAGE_ACCEPTANCE`** *(ADR-018 remains `Proposed`; this dossier does NOT accept ADR-018, close M0-OP4, declare M0 GO, authorize M1, or establish Production Readiness.)*

---

## 1. Complete ADR-018 Decision Inventory

| Decision | Topic | Current Authority / Status | Source |
|---|---|---|---|
| **D1** | Vertical-neutral shared commerce core | **`OWNER_APPROVED` (`2026-12-24`)** | `M0.6-Owner-Governance-Decision-Record.md` |
| **D2** | `StoreVerticalProfile`, vertical allow-list & Default Catalog compatibility | **`OWNER_APPROVED` (`2026-12-24`)** (clarification scope) | `ADR-018-Owner-Decision-Proposal.md`, `M0.6-Owner-Governance-Decision-Record.md` |
| **D3** | Capability vs Module distinction; modular monolith first | **`OWNER_APPROVED` (`2026-12-24`)** | `M0.6-Owner-Governance-Decision-Record.md` |
| **D4** | Optional, blank-by-default, additive-only Electronics starter | **`OWNER_APPROVED` (`2026-12-24`)** *(partial-run & concurrency verification required before exposing concurrent/retriable provisioning)* | `M0.6-Owner-Governance-Decision-Record.md` |
| **D5** | Optional Store-scoped `ProductGroup` referencing same-Store `StoreListings` | **`OWNER_APPROVED` (`2026-12-24`)** *(deferred after Stage 3B)* | `ADR-018-Owner-Decision-Proposal.md`, `M0.6-Owner-Governance-Decision-Record.md` |
| **D6–D12** | Commercial ownership, Catalog ownership, memberships, selling identity, pricing/inventory scope, `SalesChannel`/`StockLocation` | **Superseded & Governed by Accepted `ADR-019` (`D1–D6`)** | `ADR-019-ADR-018-Model-C-Amendment.md` |
| **D13** | Explicit reference hierarchy (Accepted ADR > Target/Roadmap > Source/Migration > Live DB) | **`OWNER_APPROVED` (`2026-12-24`)** | `M0.6-Owner-Governance-Decision-Record.md` |

---

## 2. Accepted `ADR-019` Supersessions (`Model C`)

`ADR-019` (`Accepted`, `2026-12-24`) is binding for original `ADR-018` Decisions `6–12`:
- **`MerchantAccount 1:N Store`** is the commercial ownership / tenant boundary.
- **`Store`** remains the independent operational commerce scope (`StoreId` preserved on operational records).
- **Model C Catalog:** Catalogs and canonical Products/Variants belong to `MerchantAccount`; `StoreCatalogs`, `StoreListings`, and `StoreVariantOffers` express store-specific selling.
- **Memberships:** Separate from customer profiles; parent revocation enforced at runtime/auth.
- **`SalesChannel` / `StockLocation`:** Deferred to Stage 4.
- **`ADR-018-F-01`** (the former ADR-record authority contradiction) is **`CLOSED`**.

---

## 3. Cross-Document Consistency Findings

Checked across: `ADR-018`, `ADR-019`, `ADR-018-Post-ADR019-Architecture-Review.md`, `ADR-018-Owner-Decision-Proposal.md`, `ADR-018-Implementation-and-Migration-Roadmap.md`, `ADR-018-Target-Domain-Model.md`, `M0.6-Owner-Governance-Decision-Record.md`, and `M0.6-Governance-Decision-Matrix.csv`.

1. **Consistent:** Model C (`MerchantAccount 1:N Store`), accepted status of `ADR-019 D1–D6`, owner approval of `ADR-018 D1–D5` and `D13` within recorded scopes, `M0-OP4 = PENDING_FORMAL_PACKAGE_ACCEPTANCE`, `M0 = HOLD`, `M1 = BLOCKED`, `Production Readiness = BLOCKED`.
2. **Historical schema counts properly qualified (do not use as live truth):** `ADR-018-Implementation-and-Migration-Roadmap.md` retains historical `b8a091b` counts (`48` tables / `76` FKs / `44` composite FKs / `49` migrations) alongside the `f129f0b` baseline note (`42` DbSet declarations / `49` snapshot `ToTable` mappings). **Must be revalidated** against current `HEAD` (now including `AddStoreSuspensionKind`) before drafting any M1 implementation brief.
3. **Current codebase is NOT yet Model C:** `MerchantAccount`, `MerchantAccountMembership`, `StoreMembership`, `Catalog`, `StoreCatalog`, `StoreListing`, and `StoreVariantOffer` are target designs only. Current equal store ownership operates on `AspNetUsers.StoreId` + `MerchantOwner` (`ADR-020`, `ADR-021`).
4. **Historical wording note:** Older references advising "retain `Store` as commercial tenant and defer `MerchantAccount`" are explicitly superseded by accepted `ADR-019 D1/D5`.

---

## 4. Risks & Deferred Items

- Stage 2 (`Identity & Tenant Isolation`) is **Medium–High / Tier 3**; Stage 3B (`Catalog Selling Identity Cutover`) is **High** risk.
- `M0 Risk Register F-01` (unsafe destination DB cleanup) remains separately governed from `ADR-018-F-01`.
- Optional `ProductGroup` (D5) and `SalesChannel`/`StockLocation` (Stage 4) remain deferred.
- Electronics starter (D4) requires partial-first-run and concurrency verification before exposing concurrent/retriable provisioning.

---

## 5. Formal Project Owner Package Decision Wording

> Select **one** option explicitly with date. Leaving this unsigned preserves `M0-OP4 = PENDING_FORMAL_PACKAGE_ACCEPTANCE`, `M0 = HOLD`, and `M1 = BLOCKED`.

- `[ ]` **ACCEPT** — Formally accept the reconciled `ADR-018` package (original Decisions `1–5` and `13` as approved; Decisions `6–12` superseded by accepted `ADR-019 D1–D6`) as the target architecture baseline. *(Does **not** by itself declare M0 GO, authorize M1 migrations, or approve Production Readiness.)*
- `[ ]` **REVISE** — Return the package for targeted editorial or architectural revisions (list required changes).
- `[ ]` **REJECT** — Reject the package and retain the current architecture pending a new ADR proposal.

**Decision Date:** `__________` · **Authority:** Project Owner

---

## 6. Gate Separation (Non-Conflation Rule)

1. **Formal ADR-018 Package Acceptance (`M0-OP4`):** Approves the target design document only.
2. **M0 GO:** Separate governance gate requiring M0.5/M0.6 closure and risk acceptances.
3. **M1 Migration Planning / Implementation:** Separate authorization per stage (starting with Stage 1).
4. **Production Readiness / Security Sign-off:** Separate gate requiring Pilot/Production RPO/RTO, licensed SQL, FULL+log backups, WORM off-site backups, backup encryption, DP cert escrow + decrypt drill, and `deploy/sql/apply-runtime-object-permissions.sql`.
