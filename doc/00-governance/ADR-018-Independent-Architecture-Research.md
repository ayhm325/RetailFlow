# ADR-018 — Independent Architecture Research

**Access Date:** `2026-12-23`  
**Governance Baseline:** `39cf662aee96e63c4a7ad318faf173adc2224557` (`ops/m0-3-live-sql-m0-4-readiness`)  
**Application Baseline (Read-Only):** `5be445d121457e77a231264aa576152d0a6b42df` (`chore/merchant-final-polish`)  
**Scope:** Independent official-source comparative research for `ADR-018` *(does NOT approve `ADR-018` or modify code)*.

> **Evidence boundary:** All vendor claims below distinguish **documented product behavior** from **RetailFlow architectural interpretation**.

> **Historical research notice (2026-12-24):** This research predates accepted ADR-019. Its Option E recommendation (MerchantAccount above Store while retaining Store-owned Catalog/Product initially) is superseded as a composite target by owner-approved ADR-019 D1–D6, especially D3 Model C. The code observations and vendor/Microsoft/OWASP references remain useful only after revalidation against the current source baseline and only where they do not conflict with ADR-019. Do not use this document's old baseline or Option E conclusion as current authority. See [Post-ADR-019 M0-OP4 Review](./ADR-018-Post-ADR019-Architecture-Review.md).

---

> **Historical research notice (2026-12-24):** This research predates accepted ADR-019. Its Option E recommendation (MerchantAccount above Store while retaining Store-owned Catalog/Product initially) is superseded as a composite target by owner-approved ADR-019 D1–D6, especially D3 Model C. The code observations and vendor/Microsoft/OWASP references remain useful only after revalidation against the current source baseline and only where they do not conflict with ADR-019. Do not use this document's old baseline or Option E conclusion as current authority. See [Post-ADR-019 M0-OP4 Review](./ADR-018-Post-ADR019-Architecture-Review.md).

## 1. Commerce Platform Comparison

| Dimension | Shopify | commercetools | Vendure | Medusa |
|---|---|---|---|---|
| **Top-level container** | **Organization** | **Organization** → **Project** | Instance / **Seller** | **Store** Module (single backend) |
| **Store concept** | **Store** (child of Org) | **Store** (subset inside Project, data fencing) | **Channel** (often 1:1 with tenant/shop) | **Sales Channel** + **Region** |
| **Sales channel** | Storefront, POS, apps (distinct permissions) | **Distribution Channel** (prices/assortment) & **Supply Channel** (stock) | **Channel** (serves both multi-tenant & channel roles) | **Sales Channel** Module (scoped by Publishable API Key) |
| **Catalog ownership** | Store-owned catalog (Org governs users/billing) | **Project-level master catalog** + **Product Selections** per Store | Shared instance catalog assigned to **Channels** (channel-specific price) | Shared backend catalog linked to **Sales Channels** |
| **Membership & RBAC** | **Org-level roles** + **Store-level roles** + targeted store access | **Teams** in Org with scoped access per Project & Store | **Roles** bound to specific **Channels** + CRUD permissions | Admin auth separate from storefront Publishable API Keys |
| **Isolation strategy** | Logical Org/Store boundary | Project isolation + Store **data fencing** | Channel-aware entities & channel-scoped Roles | Automatic core `/store/*` filtering via `x-publishable-api-key` |
| **Key limitation / complexity** | Enterprise Plus features (user groups, custom roles) add complexity | `Project` layer is designed for enterprise Dev/Stage/Prod isolation | Overloading `Channel` for both Tenant and Sales Channel can blur ownership | **Custom `/store/*` routes are NOT automatically scoped** unless dev reads `req.publishable_key_context` |
| **What RetailFlow should adopt** | Separate **Organization/Merchant** ownership/billing/users from **Store** admin permissions | **Data fencing** concept + future optional **Product Selections** + separate Distribution vs Supply concepts | Channel-scoped **Roles** & channel-aware **StockLocations** | **Explicit API-key/channel context** on storefront & custom routes; **Regions** separate from tenants |
| **What RetailFlow should NOT copy** | Full Plus custom-role/user-group engine in initial release | Separate `Organization → Project → Store` hierarchy (no current need for `Project`) | Collapsing `MerchantAccount`, `Store`, and `SalesChannel` into a single `Channel` entity | Relying on implicit middleware without explicit scoping tests on custom routes |

### Official Vendor Citations (`2026-12-23`)
- **Shopify:** [Organization permissions](https://help.shopify.com/en/manual/your-account/users/roles/permissions/organization-permissions), [Store permissions](https://help.shopify.com/en/manual/your-account/users/roles/permissions/store-permissions)
- **commercetools:** [Organizations, Teams, and Projects](https://docs.commercetools.com/administration-and-configuration/organizations-teams-projects), [Projects](https://docs.commercetools.com/learning-model-your-business-structure/organizations-and-projects/projects), [Project Configuration Overview](https://docs.commercetools.com/commerce/project-configuration-overview)
- **Vendure:** [Channels](https://docs.vendure.io/current/framework/core-concepts/channels), [Roles](https://docs.vendure.io/current/framework/core-concepts/roles)
- **Medusa:** [Publishable API Keys](https://docs.medusajs.com/resources/commerce-modules/sales-channel/publishable-api-keys), [Store API — Publishable API Key](https://docs.medusajs.com/api/store/publishable-api-key), [Multi-Region Store Recipe](https://docs.medusajs.com/resources/recipes/multi-region-store)

---

## 2. Microsoft Multi-Tenant, EF Core & SQL Server RLS Guidance

### 2.1 Storage Isolation Models ([Microsoft Storage Approaches](https://learn.microsoft.com/en-us/azure/architecture/guide/multitenant/approaches/storage-data))

| Approach | Operational Cost | Migration Complexity | Backup/Restore Per Tenant | Blast Radius | RetailFlow Fit |
|---|---|---|---|---|---|
| **Shared DB + Shared Schema (discriminator)** | Lowest | Lowest | Hard (logical export) | Highest if bug leaks | **Best current & initial SaaS fit** (preserves existing 49 migrations & composite FKs) |
| **Schema-per-Tenant** | Medium | High (N schemas) | Hard | Medium | Poor fit for SQL Server/EF Core SaaS with growing store count |
| **Database-per-Tenant** | Highest | High (fleet migrations) | Easiest | Lowest | Overkill now; **keep as Stage 5 enterprise/residency option** |
| **Hybrid (Shared + Dedicated)** | Tiered | Medium-High | Per tier | Tiered | **Recommended long-term target** once large/regulated tenants justify dedicated DBs |

Identity guidance ([Microsoft Multitenant Identity](https://learn.microsoft.com/en-us/azure/architecture/guide/multitenant/considerations/identity)): separate **authentication** (who the user is) from **authorization** (which tenant/store memberships and roles apply).

### 2.2 EF Core Multi-Tenancy ([EF Core Multitenancy](https://learn.microsoft.com/en-us/ef/core/miscellaneous/multitenancy), [Global Query Filters](https://learn.microsoft.com/en-us/ef/core/querying/filters))
- **Documented behavior:** `HasQueryFilter` appends tenant predicates to LINQ reads only; writes require explicit stamping/validation in `SaveChanges`/`SaveChangesAsync` or interceptors.
- **Documented limitations:** `.IgnoreQueryFilters()`, raw SQL (`FromSql`/`ExecuteSql`), background workers without ambient context, and `DbContext` pooling/factory reuse if tenant state is captured incorrectly.
- **Verified RetailFlow reality (`5be445d`):** `HasQueryFilter`: **0 files**; `IgnoreQueryFilters`: **0 files**; `AddDbContextPool`: **0 files**; `IDbContextFactory`: **0 files**; `FromSqlInterpolated`: **1 file** (`CustomerReturnService.cs`); `ExecuteSql*`: **7 files**. **No pooling/factory leakage exists today**, but EF Core Global Query Filters are absent.

### 2.3 SQL Server Row-Level Security ([SQL Server RLS](https://learn.microsoft.com/en-us/sql/relational-databases/security/row-level-security?view=sql-server-ver17))
- **Documented behavior:** Inline table-valued predicate functions bound via `CREATE SECURITY POLICY` with `FILTER` and `BLOCK` predicates enforce isolation at the SQL engine layer using `SESSION_CONTEXT`.
- **Operational caveats:** Shared connection pooling **requires** resetting/initializing `SESSION_CONTEXT` cleanly on every connection open (risk of stale context if misused); adds testing/migration complexity for admin/maintenance jobs.
- **Recommendation for RetailFlow:** **Defense-in-depth control (Stage 2/5 optional for production)**, **NOT** the primary enforcement boundary and **NOT** required before M0.6 decisions.

---

## 3. OWASP Multi-Tenant Security & Testing Guidance

Official references (`2026-12-23`):
- [Multi-Tenant Security Cheat Sheet](https://cheatsheetseries.owasp.org/cheatsheets/Multi_Tenant_Security_Cheat_Sheet.html)
- [Authorization Cheat Sheet](https://cheatsheetseries.owasp.org/cheatsheets/Authorization_Cheat_Sheet.html)
- [Authorization Regression Testing Cheat Sheet](https://cheatsheetseries.owasp.org/cheatsheets/Authorization_Regression_Testing_Cheat_Sheet.html)

**Core mandates adopted into RetailFlow review:**
1. Derive tenant identity from **verified server-side identity + membership**; client-supplied `TenantId`/`StoreId`/`SalesChannelId` may **select** scope, never **prove** authorization.
2. Prevent **horizontal escalation (IDOR)** and **vertical escalation** across CRUD, bulk ops, nested entities, exports, cache keys, search indexes, object storage, and background jobs.
3. Enforce **continuous automated regression tests** with at least two independent tenants asserting `403 Forbidden` / `404 Not Found` and zero foreign records returned.
