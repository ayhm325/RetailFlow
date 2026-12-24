# ADR-018 — Tenant Isolation & Security Assessment

**Status:** **`PROPOSED — REVIEW ARTIFACT`** *(no code/SQL/RLS changes made)*  
**Application Baseline Inspected (Read-Only):** `5be445d121457e77a231264aa576152d0a6b42df`  
**Prior M0.4 Schema Context:** `50` user tables (`37` with `StoreId`, `13` global/reference/framework), `76` FKs (`44` composite FKs), `49` migrations (`MATCH`).

> **Historical security assessment notice (2026-12-24):** This assessment's source findings are explicitly tied to application baseline `5be445d` and must not be presented as a current-main audit. Its Store-centric identity/tenant assumptions are superseded where they conflict with accepted ADR-019 D1/D2/D5 and the Model C target. The security controls and test categories remain useful proposed defense-in-depth requirements, subject to current-source revalidation. The current baseline findings and unresolved design boundaries are in [ADR-018-Post-ADR019-Architecture-Review.md](./ADR-018-Post-ADR019-Architecture-Review.md). No code, SQL, RLS, or production security control is implemented or approved by this historical assessment.

---

## 1. Current RetailFlow Security Audit Findings (Source-Verified)

| Check | Actual Code Finding (`5be445d`) | Risk / Implication |
|---|---|---|
| `HasQueryFilter` / `IgnoreQueryFilters` | **0 files** (no EF Core Global Query Filters) | Missing one `.Where(x => x.StoreId == ...)` silently risks cross-store read/write |
| `AddDbContextPool` / `IDbContextFactory` | **0 files** | No context-pool/factory tenant-leakage risk today |
| SQL Server RLS / `SESSION_CONTEXT` | **0 files** | Database relies on composite FKs (referential integrity), not row-read filtering |
| `FromSql` / `ExecuteSql` | `1` `FromSqlInterpolated` (`CustomerReturnService.cs`); `7` `ExecuteSql*` sites | Any future RLS or Global Query Filter must audit raw SQL paths explicitly |
| `RetailFlowIdentityUser.StoreId` | Nullable `Guid?`; **duplicate emails allowed across different stores** (`UX_AspNetUsers_StoreId_NormalizedEmail` where `StoreId IS NOT NULL`) | **Blocks simple transition to global user identity** without duplicate-email reconciliation |
| `TenantClaimMatchEndpointFilter` | Compares single `store_id` claim to resolved `Store.StoreId` | Assumes **1 user = 1 store**; blocks multi-store staff until membership-based authorization exists |
| `MerchantInvitation` | `CK_MerchantInvitations_Role` hard-coded to **`[Role] = 2`** (`MerchantOwner`) | Blocks inviting non-owner staff/store managers until expanded |
| `AppRole` | `Customer`, `MerchantOwner`, `PlatformAdmin` only | No `MerchantStaff`, `OrganizationOwner`, or store-scoped permissions |
| Composite FKs (`InventoryItem`, etc.) | Strong `StoreId`-aware composite FKs (e.g., `FK_InventoryItems_Products_StoreId_ProductId`, `FK_InventoryItems_ProductVariants_StoreId_ProductId_VariantId`) | **Major strength** — preserves cross-store referential integrity in SQL |
| `PlatformAdmin` | `StoreId IS NULL`, MFA enforced on cookie events, explicit endpoints | Must retain strict audit logging for every cross-tenant action |

---

## 2. Security Boundary & Defense-in-Depth Stack

**Target authorization chain:**  
`Verified AppUser → Active Membership (MerchantAccount / Store) → Authorized Scope → Commerce Resource`

> **Non-negotiable rule:** Client-supplied `TenantId`, `MerchantAccountId`, `StoreId`, or `SalesChannelId` (route, query, header, body, or hostname) may **select** a target resource; they **never** prove ownership or authorization.

| Layer | Role | Known Limitation |
|---|---|---|
| **1. Server-side Tenant/Store Context** | Resolves active `MerchantAccountId` + `StoreId` from verified session + membership | Cannot protect direct DB/raw SQL access |
| **2. Authorization Policies & Handlers** | Enforces Org vs Store role & explicit membership on every endpoint | Requires regression tests for every new route |
| **3. Explicit Ownership Checks & DTO Validation** | Rejects mismatched IDs in service/handler write paths | Developer-dependent |
| **4. EF Core Global Query Filters (Stage 2)** | Safety net appending `StoreId` filter to LINQ reads | Bypassed by `.IgnoreQueryFilters()`, raw SQL, and does not validate writes |
| **5. SQL Composite Unique Keys & FKs** | Guarantees no cross-store/cross-merchant references (`(StoreId, Id)`, `(MerchantAccountId, Id)`) | Prevents invalid writes/links, not accidental unfiltered `SELECT`s |
| **6. SQL Server RLS (Optional Stage 2/5)** | Engine-level `FILTER` / `BLOCK` predicate via `SESSION_CONTEXT` | Connection-pool leakage risk if `SESSION_CONTEXT` isn't reset; maintenance complexity |

---

## 3. Non-Database Tenant Isolation Requirements

| Subsystem | Isolation Requirement |
|---|---|
| **Cache (in-memory / Redis)** | Key prefix must include `merchant:{id}:store:{id}:...` (never bare resource IDs) |
| **Object Storage / Product Media** | Store ownership validated in DB before issuing download/upload URLs *(path prefixes are NOT authorization)* |
| **Search Indexes** | Every query and projection scoped by `StoreId` / `SalesChannelId` filter enforced server-side |
| **Background Jobs / Outbox** | Explicit `MerchantAccountId` + `StoreId` payload persisted on enqueue; worker sets context explicitly and fails closed if missing |
| **Webhooks & Notifications** | Signed/verified payloads mapped to verified `StoreId`; zero cross-store suppression or routing leaks |
| **Exports / Imports / Reports** | Scoped queries + ownership validation + audit trail on generation and download |
| **Idempotency Keys / Rate Limits** | Scoped per `StoreId` (+ `UserId`/endpoint where applicable) |
| **Audit Logs** | Record `ActorUserId`, `MerchantAccountId`, `StoreId`, `IsPlatformAdminOverride`, action, correlation ID |

---

## 4. Required Multi-Tenant Security Test Strategy (OWASP-Aligned)

Provision **minimum 2 `MerchantAccounts` (`M-A`, `M-B`)** with **multiple `Stores` (`A1`, `A2`, `B1`)** before accepting real external merchants:

- **Identity & Membership:** User in `M-A` denied `M-B`; `A1`-only user denied `A2`; revoked/disabled membership immediately returns `403`; store-switch tampering denied; `PlatformAdmin` cross-tenant access explicitly audited.
- **CRUD & Nested Resources:** Cross-tenant `SELECT`/`INSERT`/`UPDATE`/`DELETE`, read-by-ID, bulk ops, `ProductVariant`, `Order`, `Customer`, `Inventory`, media upload/download return `403`/`404` with **zero foreign records or IDs**.
- **Catalog & Channel:** Unauthorized cross-merchant product assignment rejected; channel-scoped storefront route (including **custom routes**) never returns unpublished/other-channel products or inventory.
- **Infrastructure:** Cache-key collision tests, background-job missing-context fail-closed tests, search/export/import isolation, webhook scoping, idempotency-key isolation.
- **Database Integrity (Negative Tests):** SQL rejects cross-store FKs (`Store A` referencing `Store B`'s `Product`/`Variant`/`Category`), invalid `(MerchantAccountId, StoreId)` pairs, and duplicate scoped SKUs.
