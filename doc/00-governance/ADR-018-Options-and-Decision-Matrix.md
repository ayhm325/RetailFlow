# ADR-018 — Options Comparison & Decision Matrix

**Status:** **`PROPOSED — HISTORICAL OPTIONS ANALYSIS`** *(weights below are review criteria, not owner-approved policy)*  
> **Historical decision-matrix notice (2026-12-24):** This matrix predates the Project Owner's approval of D1–D6 and acceptance of ADR-019. Its Option E score/recommendation is no longer a current recommendation: the Store-owned-catalog / 1:1 bridge portion is superseded by accepted ADR-019 D3 (Model C). The accepted D1/D5 ownership and membership decisions are authoritative in ADR-019. Preserve this matrix as historical option analysis; do not use its scores as a current decision or as evidence that the complete ADR-018 package is accepted. See [Post-ADR-019 M0-OP4 Review](./ADR-018-Post-ADR019-Architecture-Review.md).

**Scale:** `1` (Poor) to `5` (Excellent).

> **Historical decision-matrix notice (2026-12-24):** This matrix predates the Project Owner's approval of D1–D6 and acceptance of ADR-019. Its Option E score/recommendation is no longer a current recommendation: the Store-owned-catalog / 1:1 bridge portion is superseded by accepted ADR-019 D3 (Model C). The accepted D1/D5 ownership and membership decisions are authoritative in ADR-019. Preserve this matrix as historical option analysis; do not use its scores as a current decision or as evidence that the complete ADR-018 package is accepted. See [Post-ADR-019 M0-OP4 Review](./ADR-018-Post-ADR019-Architecture-Review.md).

---

## 1. Options Evaluated

- **Option A — Store-as-Tenant (`ADR-018` current draft):** `Store → Store-owned data`; defer `MerchantAccount`/`StoreMembership`.
- **Option B — Full `MerchantAccount → Store` (Upfront):** Introduce `MerchantAccount` immediately with merchant-level shared catalog and `MerchantAccountId` on all tables.
- **Option C — `Organization → Project → Store` (commercetools-style):** Add an extra `Project` container between `Organization` and `Store`.
- **Option D — Store + `StoreMembership` only (no `MerchantAccount`):** Global users join multiple stores via `StoreMembership`; defer commercial owner entity.
- **Option E — Phased Hybrid (`MerchantAccount → Store` + Target Model C Hybrid Catalog):** Add `MerchantAccount` as top-level commercial/security owner above `Store` in Stage 1 (with `MerchantAccountMembership` + optional `StoreMembership` and **no auto-merge** of duplicate emails). Adopt **Model C** (`MerchantAccount` owns 1+ `Catalogs`; `Store` attaches compatible `Catalog(s)` via `StoreListing` / `StoreVariantOffer`) in **Stage 3** via an additive 1:1 `Catalog`-per-`Store` bridge—rather than permanently locking into Store-owned `Product` (`Model A`). Defer `SalesChannel` and `StockLocation` implementation to Stage 3/4.

---

## 2. Weighted Scoring Matrix

| Criterion | Weight | A: Store-as-Tenant | B: Full `MerchantAccount` Upfront | C: `Org → Project → Store` | D: Store + Membership | **E: Phased Hybrid** |
|---|---:|---:|---:|---:|---:|---:|
| Tenant isolation & security | 20% | 3.5 | 4.5 | 4.5 | 3.5 | **4.5** |
| Domain correctness & ownership clarity | 15% | 2.5 | 4.5 | 3.5 | 3.0 | **4.5** |
| Multi-store merchant support | 15% | 1.5 | 5.0 | 4.5 | 3.0 | **4.5** |
| Catalog & product flexibility | 15% | 3.5 | 4.5 | 4.5 | 3.5 | **4.0** |
| Future multi-vertical extensibility | 10% | 4.0 | 4.5 | 4.5 | 4.0 | **4.5** |
| Migration cost & reversibility | 10% | 5.0 | 2.0 | 1.5 | 4.0 | **4.0** |
| Operational complexity | 5% | 5.0 | 2.5 | 2.0 | 4.0 | **4.0** |
| Query performance & scalability | 5% | 4.5 | 3.5 | 3.5 | 4.5 | **4.5** |
| Membership & permission model | 5% | 1.5 | 4.5 | 4.5 | 3.5 | **4.5** |
| **Weighted Total (out of 5.00)** | **100%** | **3.18** | **4.15** | **3.88** | **3.50** | **4.35** |

### Why Each Score Matters (Key Trade-Offs)
- **Option A (`3.18`):** Zero migration cost today, **but** locks in duplicate-email `AspNetUsers`, single-store `store_id` claim, and no commercial billing/ownership parent—turning future multi-store support into a painful data/identity refactor.
- **Option B (`4.15`):** Strong target semantics, **but** pushing merchant-level shared catalog + duplicating `MerchantAccountId` across all 37 tables upfront causes unnecessary migration churn before real multi-store demand exists.
- **Option C (`3.88`):** `Project` solves enterprise Dev/Stage/Prod isolation inside one SaaS account—no RetailFlow requirement exists today.
- **Option D (`3.50`):** Solves multi-store user access **partially**, but still leaves billing, subscription, legal ownership, and org-wide permissions orphaned.
- **Option E (`4.35` — Recommended):** Captures the **irreversible boundary right** (`MerchantAccount` above `Store` + membership readiness) while **avoiding premature complexity** (retains Store-owned catalog, `StoreId` composite FKs, and defers `SalesChannel`/`StockLocation`/shared catalog until justified).

---

## 3. Sensitivity Analysis

| Business Assumption Shift | Winning Option | Why |
|---|---|---|
| Confirmed **single-store-only** merchants permanently | **Option A** | No need for `MerchantAccount` or multi-store RBAC |
| **Shared cross-store catalog** required on Day 1 | **Option B** | Justifies upfront `MerchantCatalog` + `StoreListing` |
| Standard **multi-tenant, multi-store SaaS** *(stated product direction)* | **Option E** | Protects irreversible ownership/identity boundaries with minimal Day-1 churn |
| Enterprise **separate Prod/Stage projects per customer** | **Option C** | Only case justifying `Project` layer |
